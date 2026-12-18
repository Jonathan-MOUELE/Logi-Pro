package studio.opencraft.companion

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.OutputStreamWriter
import java.net.HttpURLConnection
import java.net.URL

data class StudioStatus(
    val project: String = "Déconnecté",
    val timecode: String = "00:00:00:00",
    val playing: Boolean = false,
    val ratio: String = "16:9",
    val connected: Boolean = false
)

data class GuideStep(val id: Int, val title: String, val tip: String)

class CompanionApiClient(
    private val hostUrlProvider: () -> String,
    private val pinProvider: () -> String
) {
    private fun baseUrl(): String = hostUrlProvider().trim().trimEnd('/')

    suspend fun fetchStatus(): StudioStatus = withContext(Dispatchers.IO) {
        try {
            val conn = (URL("${baseUrl()}/api/status").openConnection() as HttpURLConnection).apply {
                connectTimeout = 2000
                readTimeout = 2000
                setRequestProperty("X-OpenCraft-Token", pinProvider().trim())
            }
            if (conn.responseCode != 200) return@withContext StudioStatus(connected = false)
            val body = conn.inputStream.bufferedReader().readText()
            val json = JSONObject(body)
            StudioStatus(
                project = json.optString("project", "OpenCraft Studio"),
                timecode = json.optString("timecode", "00:00:00:00"),
                playing = json.optBoolean("playing", false),
                ratio = json.optString("ratio", "16:9"),
                connected = true
            )
        } catch (_: Exception) {
            StudioStatus(connected = false)
        }
    }

    suspend fun fetchPreviewBitmap(): Bitmap? = withContext(Dispatchers.IO) {
        try {
            val conn = (URL("${baseUrl()}/api/preview.jpg?t=${System.currentTimeMillis()}").openConnection() as HttpURLConnection).apply {
                connectTimeout = 2000
                readTimeout = 2500
                setRequestProperty("X-OpenCraft-Token", pinProvider().trim())
            }
            if (conn.responseCode != 200) return@withContext null
            conn.inputStream.use { BitmapFactory.decodeStream(it) }
        } catch (_: Exception) {
            null
        }
    }

    suspend fun sendCommand(command: String, args: JSONObject? = null): Boolean = withContext(Dispatchers.IO) {
        try {
            val payload = JSONObject().apply {
                put("command", command)
                if (args != null) put("args", args)
            }
            val conn = (URL("${baseUrl()}/api/command").openConnection() as HttpURLConnection).apply {
                requestMethod = "POST"
                doOutput = true
                connectTimeout = 2000
                readTimeout = 2500
                setRequestProperty("Content-Type", "application/json")
                setRequestProperty("X-OpenCraft-Token", pinProvider().trim())
            }
            OutputStreamWriter(conn.outputStream).use { it.write(payload.toString()) }
            conn.responseCode in 200..299
        } catch (_: Exception) {
            false
        }
    }

    suspend fun fetchGuideSteps(): List<GuideStep> = withContext(Dispatchers.IO) {
        try {
            val conn = (URL("${baseUrl()}/api/guide").openConnection() as HttpURLConnection).apply {
                connectTimeout = 2000
                readTimeout = 2000
            }
            if (conn.responseCode != 200) return@withContext defaultGuide()
            val arr = JSONObject(conn.inputStream.bufferedReader().readText()).optJSONArray("steps")
                ?: return@withContext defaultGuide()
            (0 until arr.length()).map { i ->
                val obj = arr.getJSONObject(i)
                GuideStep(obj.optInt("id", i + 1), obj.optString("title"), obj.optString("tip"))
            }
        } catch (_: Exception) {
            defaultGuide()
        }
    }

    private fun defaultGuide(): List<GuideStep> = listOf(
        GuideStep(1, "Importer & Proxies Pro", "Glissez vos rushs Nikon/Leica/Samsung/MP4 sur V1/V2 ou utilisez Sync Pro (SHA-256 + Proxy 720p auto)."),
        GuideStep(2, "Montage DaVinci & Pistes", "Espace : Lecture, Ctrl+B : Couper, M : Marqueur, Shift+Suppr : Ripple, + Vidéo/+ Texte/+ Audio pour pistes illimitées."),
        GuideStep(3, "Titres, Stickers & Shaders", "98 polices Google Fonts, 32 presets texte, 32 stickers animés, 106 transitions GPU et 61 effets SkSL."),
        GuideStep(4, "Couleur, Scopes & IA", "Chargez une LUT N-Log/L-Log/S-Log3 puis cliquez IA Couleur pour équilibrer automatiquement vos scopes."),
        GuideStep(5, "Thèmes RGB & Export 4K", "Changez la couleur Studio (Rouge Crimson, Bleu Pro, Vert RGB, Perso) depuis la barre haute ou ce téléphone.")
    )
}
