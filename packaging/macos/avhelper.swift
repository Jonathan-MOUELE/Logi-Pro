import Foundation
import AVFoundation
import CoreGraphics
import CoreMedia
import ImageIO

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

let args = CommandLine.arguments
if args.count < 2 || args[1] == "--help" || args[1] == "-h" {
    print("Logi Pro macOS AVFoundation Helper v1.0 (probe | frame | image | audio)")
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
case "image":
    guard args.count >= 4 else { exit(2) }
    let maxDim = max(64, Int(args[3]) ?? 2048)
    exit(runImage(path: args[2], maxDim: maxDim))
case "audio":
    guard args.count >= 4 else { exit(2) }
    exit(runExtractAudioWav(path: args[2], outWavPath: args[3]))
default:
    writeStderr("Unknown subcommand: \(args[1])")
    exit(2)
}
