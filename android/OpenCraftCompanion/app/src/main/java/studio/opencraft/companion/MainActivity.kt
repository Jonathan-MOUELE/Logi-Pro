package studio.opencraft.companion

import android.graphics.Bitmap
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import org.json.JSONObject

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            OpenCraftCompanionApp()
        }
    }
}

@Composable
fun OpenCraftCompanionApp() {
    var accent by remember { mutableStateOf(Color(0xFFFF2D46)) } // Default Crimson Red
    var hostUrl by remember { mutableStateOf("http://192.168.1.20:17890") }
    var pin by remember { mutableStateOf("") }
    var selectedTab by remember { mutableIntStateOf(0) }
    var status by remember { mutableStateOf(StudioStatus()) }
    var previewBitmap by remember { mutableStateOf<Bitmap?>(null) }
    var guideSteps by remember { mutableStateOf<List<GuideStep>>(emptyList()) }
    var exposure by remember { mutableFloatStateOf(0f) }
    var contrast by remember { mutableFloatStateOf(0f) }
    var saturation by remember { mutableFloatStateOf(1f) }

    val scope = rememberCoroutineScope()
    val api = remember { CompanionApiClient({ hostUrl }, { pin }) }

    LaunchedEffect(hostUrl, pin) {
        guideSteps = api.fetchGuideSteps()
        while (true) {
            status = api.fetchStatus()
            if (status.connected) {
                previewBitmap = api.fetchPreviewBitmap()
            }
            delay(850)
        }
    }

    val darkBg = Color(0xFF08090D)
    val panelBg = Color(0xFF12151F)
    val borderCol = Color(0xFF252B3C)

    MaterialTheme(
        colorScheme = darkColorScheme(
            primary = accent,
            background = darkBg,
            surface = panelBg,
            onPrimary = Color.White,
            onBackground = Color(0xFFF1F5F9),
            onSurface = Color(0xFFF1F5F9)
        )
    ) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .background(darkBg)
                .statusBarsPadding()
                .padding(14.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column {
                    Text("OpenCraft Companion", fontSize = 18.sp, fontWeight = FontWeight.Bold, color = Color.White)
                    Text(status.project, fontSize = 12.sp, color = Color(0xFF94A3B8))
                }
                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(99.dp))
                        .background(if (status.connected) accent else Color(0xFF334155))
                        .padding(horizontal = 12.dp, vertical = 4.dp)
                ) {
                    Text(if (status.connected) "LIVE • ${status.ratio}" else "HORS LIGNE", fontSize = 11.sp, fontWeight = FontWeight.Bold, color = Color.White)
                }
            }

            Spacer(Modifier.height(10.dp))

            // Host & Security PIN Card
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(panelBg)
                    .border(1.dp, borderCol, RoundedCornerShape(12.dp))
                    .padding(10.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                OutlinedTextField(
                    value = hostUrl,
                    onValueChange = { hostUrl = it },
                    label = { Text("IP Studio PC", fontSize = 11.sp) },
                    singleLine = true,
                    modifier = Modifier.weight(1.7f)
                )
                OutlinedTextField(
                    value = pin,
                    onValueChange = { pin = it },
                    label = { Text("PIN", fontSize = 11.sp) },
                    singleLine = true,
                    modifier = Modifier.weight(1f)
                )
            }

            Spacer(Modifier.height(10.dp))

            // Navigation Tabs: Montage | Couleur & RGB | Guide Studio
            TabRow(selectedTabIndex = selectedTab, containerColor = panelBg, contentColor = accent) {
                Tab(selected = selectedTab == 0, onClick = { selectedTab = 0 }, text = { Text("Montage") })
                Tab(selected = selectedTab == 1, onClick = { selectedTab = 1 }, text = { Text("Couleur & RGB") })
                Tab(selected = selectedTab == 2, onClick = { selectedTab = 2 }, text = { Text("Guide Pro") })
            }

            Spacer(Modifier.height(10.dp))

            when (selectedTab) {
                0 -> {
                    // Live Viewport Monitor + Timecode + Transport Grid
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(180.dp)
                            .clip(RoundedCornerShape(12.dp))
                            .background(Color(0xFF050608))
                            .border(1.dp, borderCol, RoundedCornerShape(12.dp)),
                        contentAlignment = Alignment.Center
                    ) {
                        val bmp = previewBitmap
                        if (bmp != null) {
                            Image(
                                bitmap = bmp.asImageBitmap(),
                                contentDescription = "Moniteur Direct",
                                contentScale = ContentScale.Fit,
                                modifier = Modifier.fillMaxSize()
                            )
                        } else {
                            Text("Aperçu direct en attente de connexion...", color = Color(0xFF64748B), fontSize = 12.sp)
                        }
                    }

                    Text(
                        status.timecode,
                        fontFamily = FontFamily.Monospace,
                        fontWeight = FontWeight.ExtraBold,
                        fontSize = 24.sp,
                        color = accent,
                        modifier = Modifier.align(Alignment.CenterHorizontally).padding(vertical = 8.dp)
                    )

                    val actions = listOf(
                        "Lecture / Pause" to "ui.toggle_play",
                        "Couper (Ctrl+B)" to "timeline.split_clip",
                        "Image -1" to "ui.step_back",
                        "Image +1" to "ui.step_forward",
                        "Marqueur (M)" to "timeline.add_marker",
                        "+ Piste Vidéo" to "timeline.add_track",
                        "Freeze Frame" to "timeline.freeze_frame",
                        "Inverser" to "timeline.toggle_reverse",
                        "Annuler" to "project.undo",
                        "Rétablir" to "project.redo"
                    )
                    LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        items(actions.chunked(2)) { pair ->
                            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                pair.forEachIndexed { idx, (label, cmd) ->
                                    Button(
                                        onClick = {
                                            scope.launch {
                                                val args = if (cmd == "timeline.add_track") JSONObject().put("kind", "Video") else null
                                                api.sendCommand(cmd, args)
                                            }
                                        },
                                        colors = ButtonDefaults.buttonColors(
                                            containerColor = if (cmd == "ui.toggle_play") accent else Color(0xFF1A1F2E)
                                        ),
                                        shape = RoundedCornerShape(12.dp),
                                        modifier = Modifier.weight(1f).height(50.dp)
                                    ) {
                                        Text(label, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                                    }
                                }
                            }
                        }
                    }
                }
                1 -> {
                    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        Text("Exposition : ${"%.2f".format(exposure)} EV", fontSize = 12.sp)
                        Slider(value = exposure, onValueChange = { exposure = it }, valueRange = -2f..2f,
                            onValueChangeFinished = { scope.launch { api.sendCommand("color.set_primary", JSONObject().put("target", "clip").put("exposure", exposure)) } })

                        Text("Contraste : ${"%.2f".format(contrast)}", fontSize = 12.sp)
                        Slider(value = contrast, onValueChange = { contrast = it }, valueRange = -0.8f..0.8f,
                            onValueChangeFinished = { scope.launch { api.sendCommand("color.set_primary", JSONObject().put("target", "clip").put("contrast", contrast)) } })

                        Text("Saturation : ${"%.2f".format(saturation)}", fontSize = 12.sp)
                        Slider(value = saturation, onValueChange = { saturation = it }, valueRange = 0f..2f,
                            onValueChangeFinished = { scope.launch { api.sendCommand("color.set_primary", JSONObject().put("target", "clip").put("saturation", saturation)) } })

                        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            Button(onClick = { scope.launch { api.sendCommand("color.auto_balance") } }, modifier = Modifier.weight(1f)) {
                                Text("IA Auto-Balance")
                            }
                            Button(onClick = { scope.launch { api.sendCommand("color.toggle_bypass") } }, modifier = Modifier.weight(1f),
                                colors = ButtonDefaults.buttonColors(containerColor = Color(0xFF1E2434))) {
                                Text("Avant / Après")
                            }
                        }

                        Text("LUTs Caméra Log & Cinéma", fontSize = 12.sp, fontWeight = FontWeight.Bold, color = Color(0xFF94A3B8))
                        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            listOf("Nikon N-Log" to "builtin:nikon_nlog_rec709", "Leica L-Log" to "builtin:leica_llog_rec709", "Kodak 2383" to "builtin:kodak_2383").forEach { (n, id) ->
                                Button(onClick = { scope.launch { api.sendCommand("color.set_lut", JSONObject().put("lutId", id).put("intensity", 0.9)) } },
                                    modifier = Modifier.weight(1f), colors = ButtonDefaults.buttonColors(containerColor = Color(0xFF1A1F2E))) {
                                    Text(n, fontSize = 11.sp)
                                }
                            }
                        }

                        Text("Thème Interface PC (Rouge / Bleu / Vert RGB)", fontSize = 12.sp, fontWeight = FontWeight.Bold, color = Color(0xFF94A3B8))
                        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            listOf(
                                Triple("Rouge", "Crimson", Color(0xFFFF2D46)),
                                Triple("Bleu", "CyberBlue", Color(0xFF2D8CFF)),
                                Triple("Vert", "EmeraldRgb", Color(0xFF10E88A)),
                                Triple("Cyan", "NeonCyan", Color(0xFF00D1E0))
                            ).forEach { (label, preset, col) ->
                                Button(
                                    onClick = {
                                        accent = col
                                        scope.launch { api.sendCommand("ui.set_theme", JSONObject().put("preset", preset)) }
                                    },
                                    colors = ButtonDefaults.buttonColors(containerColor = col),
                                    modifier = Modifier.weight(1f)
                                ) {
                                    Text(label, fontSize = 11.sp, fontWeight = FontWeight.Bold, color = Color.White)
                                }
                            }
                        }
                    }
                }
                2 -> {
                    LazyColumn(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        items(guideSteps) { step ->
                            Column(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(12.dp))
                                    .background(panelBg)
                                    .border(1.dp, borderCol, RoundedCornerShape(12.dp))
                                    .padding(14.dp)
                            ) {
                                Text("${step.id}. ${step.title}", fontWeight = FontWeight.Bold, fontSize = 14.sp, color = accent)
                                Spacer(Modifier.height(4.dp))
                                Text(step.tip, fontSize = 12.5.sp, color = Color(0xFFCBD5E1))
                            }
                        }
                    }
                }
            }
        }
    }
}
