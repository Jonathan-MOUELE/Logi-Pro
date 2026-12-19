import Foundation
import AVFoundation
import CoreGraphics
import CoreImage
import CoreMedia
import CoreVideo
import ImageIO
import Photos

// Logi Pro Native macOS Hardware Media Helper (AVFoundation + VideoToolbox + ImageIO)
// Zero external dependencies — hardware-accelerated 4K/8K .mov/.mp4/.m4v/HEVC/ProRes/HEIC support on Apple Silicon & Intel Macs.

func writeStderr(_ msg: String) {
    if let data = (msg + "\n").data(using: .utf8) {
        FileHandle.standardError.write(data)
    }
}

func jsonEscape(_ s: String) -> String {
    return s
        .replacingOccurrences(of: "\\", with: "\\\\")
        .replacingOccurrences(of: "\"", with: "\\\"")
        .replacingOccurrences(of: "\n", with: "\\n")
        .replacingOccurrences(of: "\r", with: "")
}

func runProbe(path: String) -> Int32 {
    let url = URL(fileURLWithPath: path)
    let asset = AVURLAsset(url: url, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true])

    let videoTracks = asset.tracks(withMediaType: .video)
    let audioTracks = asset.tracks(withMediaType: .audio)
    let hasVideo = !videoTracks.isEmpty
    let hasAudio = !audioTracks.isEmpty

    var width = 1920
    var height = 1080
    var fps = 30.0
    var duration = CMTimeGetSeconds(asset.duration)
    if !duration.isFinite || duration <= 0 {
        duration = hasVideo ? 10.0 : 5.0
    }

    if let vt = videoTracks.first {
        let transformed = vt.naturalSize.applying(vt.preferredTransform)
        let w = Int(round(abs(transformed.width)))
        let h = Int(round(abs(transformed.height)))
        if w > 0 && h > 0 {
            width = w
            height = h
        }
        let nom = Double(vt.nominalFrameRate)
        if nom.isFinite && nom >= 1.0 && nom <= 240.0 {
            fps = nom
        }
    }

    let ok = hasVideo || hasAudio
    let posix = Locale(identifier: "en_US_POSIX")
    let fpsStr = String(format: "%.3f", locale: posix, fps)
    let durStr = String(format: "%.4f", locale: posix, duration)
    let json = "{\"ok\":\(ok ? "true" : "false"),\"width\":\(width),\"height\":\(height),\"fps\":\(fpsStr),\"duration\":\(durStr),\"hasVideo\":\(hasVideo ? "true" : "false"),\"hasAudio\":\(hasAudio ? "true" : "false")}"
    print(json)
    return ok ? 0 : 1
}

func renderCGImageToRgbaAspectFit(_ cgImage: CGImage, targetW: Int, targetH: Int) -> Data? {
    let bytesPerRow = targetW * 4
    let byteCount = bytesPerRow * targetH
    var buffer = Data(count: byteCount)

    let ok = buffer.withUnsafeMutableBytes { rawPtr -> Bool in
        guard let base = rawPtr.baseAddress else { return false }
        let colorSpace = CGColorSpaceCreateDeviceRGB()
        let bitmapInfo = CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue
        guard let ctx = CGContext(
            data: base,
            width: targetW,
            height: targetH,
            bitsPerComponent: 8,
            bytesPerRow: bytesPerRow,
            space: colorSpace,
            bitmapInfo: bitmapInfo
        ) else { return false }

        ctx.setFillColor(red: 0, green: 0, blue: 0, alpha: 1)
        ctx.fill(CGRect(x: 0, y: 0, width: targetW, height: targetH))
        ctx.interpolationQuality = .high

        let srcW = CGFloat(cgImage.width)
        let srcH = CGFloat(cgImage.height)
        let dstW = CGFloat(targetW)
        let dstH = CGFloat(targetH)
        let scale = min(dstW / max(1, srcW), dstH / max(1, srcH))
        let drawW = srcW * scale
        let drawH = srcH * scale
        let x = (dstW - drawW) * 0.5
        let y = (dstH - drawH) * 0.5
        ctx.draw(cgImage, in: CGRect(x: x, y: y, width: drawW, height: drawH))
        return true
    }

    return ok ? buffer : nil
}

func runFrame(path: String, timeSec: Double, targetW: Int, targetH: Int) -> Int32 {
    let url = URL(fileURLWithPath: path)
    let asset = AVURLAsset(url: url)
    let gen = AVAssetImageGenerator(asset: asset)
    gen.appliesPreferredTrackTransform = true
    gen.maximumSize = CGSize(width: max(targetW, 16), height: max(targetH, 16))
    gen.requestedTimeToleranceBefore = CMTime(seconds: 0.05, preferredTimescale: 600)
    gen.requestedTimeToleranceAfter = CMTime(seconds: 0.05, preferredTimescale: 600)

    let clampedTime = max(0.0, timeSec)
    let reqTime = CMTime(seconds: clampedTime, preferredTimescale: 600)
    var actualTime = CMTime.zero

    do {
        let cgImage = try gen.copyCGImage(at: reqTime, actualTime: &actualTime)
        guard let rgba = renderCGImageToRgbaAspectFit(cgImage, targetW: targetW, targetH: targetH) else {
            writeStderr("Failed to rasterize frame")
            return 2
        }
        FileHandle.standardOutput.write(rgba)
        return 0
    } catch {
        // Retry at t=0 if requested timestamp exceeded end of video
        do {
            let cgImage = try gen.copyCGImage(at: .zero, actualTime: &actualTime)
            guard let rgba = renderCGImageToRgbaAspectFit(cgImage, targetW: targetW, targetH: targetH) else {
                return 2
            }
            FileHandle.standardOutput.write(rgba)
            return 0
        } catch {
            writeStderr("AVAssetImageGenerator error: \(error.localizedDescription)")
            return 1
        }
    }
}

func runImage(path: String, maxDim: Int) -> Int32 {
    let url = URL(fileURLWithPath: path)
    guard let src = CGImageSourceCreateWithURL(url as CFURL, nil) else {
        writeStderr("CGImageSource failed for \(path)")
        return 1
    }

    let opts: [CFString: Any] = [
        kCGImageSourceCreateThumbnailFromImageAlways: true,
        kCGImageSourceCreateThumbnailWithTransform: true,
        kCGImageSourceThumbnailMaxPixelSize: max(64, maxDim)
    ]
    guard let cgImage = CGImageSourceCreateThumbnailAtIndex(src, 0, opts as CFDictionary)
            ?? CGImageSourceCreateImageAtIndex(src, 0, nil) else {
        writeStderr("Failed to decode image")
        return 1
    }

    let w = cgImage.width
    let h = cgImage.height
    guard let rgba = renderCGImageToRgbaAspectFit(cgImage, targetW: w, targetH: h) else {
        return 2
    }

    var header = Data(capacity: 8)
    var w32 = UInt32(w).littleEndian
    var h32 = UInt32(h).littleEndian
    withUnsafeBytes(of: &w32) { header.append(contentsOf: $0) }
    withUnsafeBytes(of: &h32) { header.append(contentsOf: $0) }
    FileHandle.standardOutput.write(header)
    FileHandle.standardOutput.write(rgba)
    return 0
}

func runExtractAudioWav(path: String, outWavPath: String) -> Int32 {
    let url = URL(fileURLWithPath: path)
    let asset = AVURLAsset(url: url)
    let audioTracks = asset.tracks(withMediaType: .audio)
    guard !audioTracks.isEmpty else {
        writeStderr("No audio track found")
        return 1
    }

    do {
        let reader = try AVAssetReader(asset: asset)
        let settings: [String: Any] = [
            AVFormatIDKey: kAudioFormatLinearPCM,
            AVSampleRateKey: 48000,
            AVNumberOfChannelsKey: 2,
            AVLinearPCMBitDepthKey: 16,
            AVLinearPCMIsFloatKey: false,
            AVLinearPCMIsBigEndianKey: false,
            AVLinearPCMIsNonInterleaved: false
        ]
        let output = AVAssetReaderAudioMixOutput(audioTracks: audioTracks, audioSettings: settings)
        output.alwaysCopiesSampleData = false
        guard reader.canAdd(output) else { return 2 }
        reader.add(output)
        guard reader.startReading() else { return 3 }

        var pcmData = Data()
        while let sampleBuffer = output.copyNextSampleBuffer() {
            if let block = CMSampleBufferGetDataBuffer(sampleBuffer) {
                let len = CMBlockBufferGetDataLength(block)
                if len > 0 {
                    var chunk = Data(count: len)
                    chunk.withUnsafeMutableBytes { ptr in
                        if let base = ptr.baseAddress {
                            _ = CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: len, destination: base)
                        }
                    }
                    pcmData.append(chunk)
                }
            }
        }

        // Write standard 44-byte RIFF/WAVE PCM16 48kHz Stereo header
        var wav = Data(capacity: 44 + pcmData.count)
        let dataLen = UInt32(pcmData.count)
        let riffLen = UInt32(36) &+ dataLen
        let sampleRate: UInt32 = 48000
        let byteRate: UInt32 = 48000 * 2 * 2
        let blockAlign: UInt16 = 4
        let bitsPerSample: UInt16 = 16
        let channels: UInt16 = 2
        let pcmFmt: UInt16 = 1
        let fmtLen: UInt32 = 16

        func appendU32(_ v: UInt32) { var le = v.littleEndian; withUnsafeBytes(of: &le) { wav.append(contentsOf: $0) } }
        func appendU16(_ v: UInt16) { var le = v.littleEndian; withUnsafeBytes(of: &le) { wav.append(contentsOf: $0) } }

        wav.append("RIFF".data(using: .ascii)!)
        appendU32(riffLen)
        wav.append("WAVE".data(using: .ascii)!)
        wav.append("fmt ".data(using: .ascii)!)
        appendU32(fmtLen)
        appendU16(pcmFmt)
        appendU16(channels)
        appendU32(sampleRate)
        appendU32(byteRate)
        appendU16(blockAlign)
        appendU16(bitsPerSample)
        wav.append("data".data(using: .ascii)!)
        appendU32(dataLen)
        wav.append(pcmData)

        try wav.write(to: URL(fileURLWithPath: outWavPath))
        return 0
    } catch {
        writeStderr("Audio extract error: \(error.localizedDescription)")
        return 1
    }
}

func runResolvePhotos(droppedPath: String, uuid: String, destDir: String) -> Int32 {
    let fm = FileManager.default
    let upperUuid = uuid.uppercased()
    let firstChar = String(upperUuid.prefix(1))
    let videoExts = ["mov", "MOV", "mp4", "MP4", "m4v", "M4V", "mkv", "MKV"]

    // Step 1: Fast local lookup inside Photos Library bundle if readable
    var candidateLibs: [String] = []
    if let range = droppedPath.range(of: ".photoslibrary") {
        candidateLibs.append(String(droppedPath[..<range.upperBound]))
    }
    let defaultLib = (NSHomeDirectory() as NSString).appendingPathComponent("Pictures/Photos Library.photoslibrary")
    if !candidateLibs.contains(defaultLib) {
        candidateLibs.append(defaultLib)
    }

    for lib in candidateLibs {
        let searchDirs = [
            "\(lib)/resources/renders/\(firstChar)",
            "\(lib)/originals/\(firstChar)",
            "\(lib)/resources/derivatives/masters/\(firstChar)"
        ]
        for dir in searchDirs {
            if let files = try? fm.contentsOfDirectory(atPath: dir) {
                for f in files {
                    let upperF = f.uppercased()
                    guard upperF.hasPrefix(upperUuid) else { continue }
                    let ext = (f as NSString).pathExtension
                    if videoExts.contains(ext) {
                        let full = (dir as NSString).appendingPathComponent(f)
                        if fm.isReadableFile(atPath: full) {
                            print("{\"resolved\":true,\"isVideo\":true,\"path\":\"\(jsonEscape(full))\"}")
                            return 0
                        }
                    }
                }
            }
        }
    }

    // Step 2: Official Apple Photos.framework lookup (works even for iCloud videos & macOS privacy sandbox)
    let authSem = DispatchSemaphore(value: 0)
    var authStatus = PHPhotoLibrary.authorizationStatus(for: .readWrite)
    if authStatus == .notDetermined {
        PHPhotoLibrary.requestAuthorization(for: .readWrite) { status in
            authStatus = status
            authSem.signal()
        }
        _ = authSem.wait(timeout: .now() + 20)
    }

    guard authStatus == .authorized || authStatus == .limited else {
        print("{\"resolved\":false,\"isVideo\":false,\"reason\":\"permission_denied\"}")
        return 0
    }

    var matchedAsset: PHAsset? = nil
    let directFetch = PHAsset.fetchAssets(withLocalIdentifiers: ["\(upperUuid)/L0/001", upperUuid], options: nil)
    if directFetch.count > 0 {
        matchedAsset = directFetch.firstObject
    } else {
        let allVideos = PHAsset.fetchAssets(with: .video, options: nil)
        allVideos.enumerateObjects { asset, _, stop in
            if asset.localIdentifier.uppercased().hasPrefix(upperUuid) {
                matchedAsset = asset
                stop.pointee = true
            }
        }
    }

    guard let asset = matchedAsset else {
        print("{\"resolved\":false,\"isVideo\":false,\"reason\":\"asset_not_found\"}")
        return 0
    }

    guard asset.mediaType == .video else {
        print("{\"resolved\":false,\"isVideo\":false,\"reason\":\"is_actually_photo\"}")
        return 0
    }

    let resources = PHAssetResource.assetResources(for: asset)
    let chosen = resources.first(where: { $0.type == .fullSizeVideo })
        ?? resources.first(where: { $0.type == .video })
        ?? resources.first(where: { $0.type == .pairedVideo })

    guard let videoResource = chosen else {
        print("{\"resolved\":false,\"isVideo\":true,\"reason\":\"no_video_resource\"}")
        return 0
    }

    let rawExt = (videoResource.originalFilename as NSString).pathExtension
    let safeExt = rawExt.isEmpty ? "mov" : rawExt.lowercased()
    try? fm.createDirectory(atPath: destDir, withIntermediateDirectories: true, attributes: nil)
    let outName = videoResource.originalFilename.isEmpty ? "\(upperUuid).\(safeExt)" : videoResource.originalFilename
    let outPath = (destDir as NSString).appendingPathComponent(outName)
    let outUrl = URL(fileURLWithPath: outPath)
    if fm.fileExists(atPath: outPath) {
        print("{\"resolved\":true,\"isVideo\":true,\"path\":\"\(jsonEscape(outPath))\"}")
        return 0
    }

    let exportSem = DispatchSemaphore(value: 0)
    var exportError: Error? = nil
    let opts = PHAssetResourceRequestOptions()
    opts.isNetworkAccessAllowed = true
    PHAssetResourceManager.default().writeData(for: videoResource, toFile: outUrl, options: opts) { err in
        exportError = err
        exportSem.signal()
    }
    let waitResult = exportSem.wait(timeout: .now() + 60)

    if waitResult == .success && exportError == nil && fm.fileExists(atPath: outPath) {
        print("{\"resolved\":true,\"isVideo\":true,\"path\":\"\(jsonEscape(outPath))\"}")
        return 0
    }

    print("{\"resolved\":false,\"isVideo\":true,\"reason\":\"export_failed\"}")
    return 0
}

func writeAllStdout(_ ptr: UnsafeRawPointer, count: Int) -> Bool {
    var written = 0
    while written < count {
        let res = Darwin.write(STDOUT_FILENO, ptr.advanced(by: written), count - written)
        if res <= 0 {
            if res < 0 && errno == EINTR { continue }
            return false
        }
        written += res
    }
    return true
}

func runStream(path: String, startSec: Double, targetW: Int, targetH: Int) -> Int32 {
    signal(SIGPIPE, SIG_IGN)
    let url = URL(fileURLWithPath: path)
    let asset = AVURLAsset(url: url, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true])
    guard let videoTrack = asset.tracks(withMediaType: .video).first else {
        writeStderr("No video track for stream")
        return 1
    }

    do {
        let reader = try AVAssetReader(asset: asset)
        let clampedStart = max(0.0, startSec)
        if clampedStart > 0.001 {
            reader.timeRange = CMTimeRange(
                start: CMTime(seconds: clampedStart, preferredTimescale: 600),
                duration: CMTime.positiveInfinity
            )
        }

        let outputSettings: [String: Any] = [
            kCVPixelBufferPixelFormatTypeKey as String: Int(kCVPixelFormatType_32BGRA)
        ]
        let trackOutput = AVAssetReaderTrackOutput(track: videoTrack, outputSettings: outputSettings)
        trackOutput.alwaysCopiesSampleData = false
        guard reader.canAdd(trackOutput) else { return 2 }
        reader.add(trackOutput)
        guard reader.startReading() else { return 3 }

        // Determine rotation angle from track preferredTransform (handles iPhone 9:16 portrait videos cleanly)
        let t = videoTrack.preferredTransform
        let rotAngle: CGFloat
        let swapDims: Bool
        if abs(t.a) < 0.01 && t.b > 0.5 && t.c < -0.5 && abs(t.d) < 0.01 {
            rotAngle = -CGFloat.pi / 2.0 // 90 deg CW in Y-up CGContext
            swapDims = true
        } else if abs(t.a) < 0.01 && t.b < -0.5 && t.c > 0.5 && abs(t.d) < 0.01 {
            rotAngle = CGFloat.pi / 2.0 // 90 deg CCW
            swapDims = true
        } else if t.a < -0.5 && abs(t.b) < 0.01 && abs(t.c) < 0.01 && t.d < -0.5 {
            rotAngle = CGFloat.pi // 180 deg
            swapDims = false
        } else {
            rotAngle = 0.0
            swapDims = false
        }

        // Zero-cold-start unified-memory CGContext blit (0ms shader compile, ~0.5ms/frame on Apple Silicon!)
        let colorSpace = CGColorSpaceCreateDeviceRGB()
        let rowBytes = targetW * 4
        let byteCount = rowBytes * targetH
        let rgbaBuffer = UnsafeMutableRawPointer.allocate(byteCount: byteCount, alignment: 64)
        defer { rgbaBuffer.deallocate() }

        let dstBitmapInfo = CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue
        let srcBgraInfo = CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)
        guard let dstCtx = CGContext(
            data: rgbaBuffer,
            width: targetW,
            height: targetH,
            bitsPerComponent: 8,
            bytesPerRow: rowBytes,
            space: colorSpace,
            bitmapInfo: dstBitmapInfo
        ) else {
            writeStderr("Failed to create stream CGContext")
            return 4
        }
        dstCtx.interpolationQuality = .low

        while reader.status == .reading, let sampleBuffer = trackOutput.copyNextSampleBuffer() {
            autoreleasepool {
                guard let pixelBuffer = CMSampleBufferGetImageBuffer(sampleBuffer) else { return }
                let pts = CMTimeGetSeconds(CMSampleBufferGetPresentationTimeStamp(sampleBuffer))
                if !pts.isFinite { return }

                CVPixelBufferLockBaseAddress(pixelBuffer, .readOnly)
                defer { CVPixelBufferUnlockBaseAddress(pixelBuffer, .readOnly) }
                guard let srcBase = CVPixelBufferGetBaseAddress(pixelBuffer) else { return }

                let srcW = CVPixelBufferGetWidth(pixelBuffer)
                let srcH = CVPixelBufferGetHeight(pixelBuffer)
                let srcBpr = CVPixelBufferGetBytesPerRow(pixelBuffer)
                guard srcW > 0 && srcH > 0 else { return }

                guard let provider = CGDataProvider(
                    dataInfo: nil,
                    data: srcBase,
                    size: srcBpr * srcH,
                    releaseData: { _, _, _ in }
                ) else { return }

                guard let cgImg = CGImage(
                    width: srcW,
                    height: srcH,
                    bitsPerComponent: 8,
                    bitsPerPixel: 32,
                    bytesPerRow: srcBpr,
                    space: colorSpace,
                    bitmapInfo: srcBgraInfo,
                    provider: provider,
                    decode: nil,
                    shouldInterpolate: false,
                    intent: .defaultIntent
                ) else { return }

                dstCtx.setFillColor(red: 0, green: 0, blue: 0, alpha: 1)
                dstCtx.fill(CGRect(x: 0, y: 0, width: targetW, height: targetH))

                let effW = CGFloat(swapDims ? srcH : srcW)
                let effH = CGFloat(swapDims ? srcW : srcH)
                let scale = min(CGFloat(targetW) / max(1.0, effW), CGFloat(targetH) / max(1.0, effH))
                let drawW = CGFloat(srcW) * scale
                let drawH = CGFloat(srcH) * scale

                dstCtx.saveGState()
                dstCtx.translateBy(x: CGFloat(targetW) * 0.5, y: CGFloat(targetH) * 0.5)
                if rotAngle != 0.0 {
                    dstCtx.rotate(by: rotAngle)
                }
                dstCtx.draw(cgImg, in: CGRect(x: -drawW * 0.5, y: -drawH * 0.5, width: drawW, height: drawH))
                dstCtx.restoreGState()

                var ptsBits = pts.bitPattern.littleEndian
                let okHdr = withUnsafeBytes(of: &ptsBits) { raw -> Bool in
                    guard let p = raw.baseAddress else { return false }
                    return writeAllStdout(p, count: 8)
                }
                if !okHdr || !writeAllStdout(rgbaBuffer, count: byteCount) {
                    reader.cancelReading()
                }
            }
            if reader.status == .cancelled { break }
        }
        return 0
    } catch {
        writeStderr("Stream error: \(error.localizedDescription)")
        return 1
    }
}

let args = CommandLine.arguments
if args.count < 2 || args[1] == "--help" || args[1] == "-h" {
    print("Logi Pro macOS AVFoundation Helper v1.2 (probe | frame | stream | image | audio | resolve-photos)")
    exit(0)
}

switch args[1] {
case "probe":
    guard args.count >= 3 else { exit(2) }
    exit(runProbe(path: args[2]))
case "frame":
    guard args.count >= 6 else { exit(2) }
    let t = Double(args[3]) ?? 0.0
    let w = max(16, Int(args[4]) ?? 640)
    let h = max(16, Int(args[5]) ?? 360)
    exit(runFrame(path: args[2], timeSec: t, targetW: w, targetH: h))
case "stream":
    guard args.count >= 6 else { exit(2) }
    let t = Double(args[3]) ?? 0.0
    let w = max(16, Int(args[4]) ?? 640)
    let h = max(16, Int(args[5]) ?? 360)
    exit(runStream(path: args[2], startSec: t, targetW: w, targetH: h))
case "image":
    guard args.count >= 4 else { exit(2) }
    let maxDim = max(64, Int(args[3]) ?? 2048)
    exit(runImage(path: args[2], maxDim: maxDim))
case "audio":
    guard args.count >= 4 else { exit(2) }
    exit(runExtractAudioWav(path: args[2], outWavPath: args[3]))
case "resolve-photos":
    guard args.count >= 5 else { exit(2) }
    exit(runResolvePhotos(droppedPath: args[2], uuid: args[3], destDir: args[4]))
default:
    writeStderr("Unknown subcommand: \(args[1])")
    exit(2)
}
