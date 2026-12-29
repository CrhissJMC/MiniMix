package com.crhissjmc.minimixer

import androidx.compose.ui.graphics.Color
import org.json.JSONArray
import org.json.JSONObject

/** Foto del mezclador tal como la envía el PC. Ver RemoteBridge.cs. */
data class Preset(val name: String, val accent: Color, val g1: Color, val g2: Color, val bg: Color)

data class ThemeState(
    val accent: Color = Color(0xFF35C6F4), val onAccent: Color = Color(0xFF10181E),
    val g1: Color = Color(0xFF12B5B0), val g2: Color = Color(0xFF9B3FE6),
    val bg: Color = Color(0xFF12151C), val panel: Color = Color(0xFF1D2129), val line: Color = Color(0xFF3A3F48),
    val text: Color = Color(0xFFD2DAE0), val dim: Color = Color(0xFFA0A7AD),
    val light: Boolean = false, val bloom: Float = .35f, val radius: Float = 12f,
    val transparency: Double = 0.0, val canTransparency: Boolean = false,
    val keys: List<String> = emptyList(), val key: Int = 0,
    val fills: List<String> = emptyList(), val fill: Int = 0,
    val presets: List<Preset> = emptyList(),
)

data class Mix(val title: String, val gain: Double, val mute: Boolean, val status: String, val hint: String,
               val devices: List<String>, val device: Int, val routes: List<Boolean>, val names: List<String>)

data class Bus(val id: String, val title: String, val gain: Double, val mute: Boolean, val status: String,
               val devices: List<String>, val device: Int, val values: Map<String, Double>)

data class App(val id: String, val title: String, val gain: Double, val mute: Boolean, val status: String,
               val routes: List<Boolean>, val canRoute: Boolean, val key1: Color, val key2: Color)

data class MixerState(val theme: ThemeState, val format: String, val mix: Mix, val buses: List<Bus>, val apps: List<App>) {
    companion object {
        fun parse(o: JSONObject): MixerState {
            val t = o.getJSONObject("theme")
            val m = o.getJSONObject("mix")
            return MixerState(
                ThemeState(
                    t.color("accent"), t.color("onAccent"), t.color("g1"), t.color("g2"), t.color("bg"), t.color("panel"),
                    t.color("line"), t.color("text"), t.color("dim"), t.getBoolean("light"),
                    t.getDouble("bloom").toFloat(), t.getDouble("radius").toFloat(),
                    t.getDouble("trans"), t.getBoolean("canTrans"),
                    t.getJSONArray("keys").strings(), t.getInt("key"), t.getJSONArray("fills").strings(), t.getInt("fill"),
                    t.getJSONArray("presets").objects { Preset(it.getString("name"), it.color("accent"), it.color("g1"), it.color("g2"), it.color("bg")) },
                ),
                o.getString("format"),
                Mix(m.getString("title"), m.getDouble("gain"), m.getBoolean("mute"), m.getString("status"), m.getString("hint"),
                    m.getJSONArray("devices").strings(), m.getInt("device"), m.getJSONArray("routes").booleans(), m.getJSONArray("names").strings()),
                o.getJSONArray("buses").objects { b ->
                    Bus(b.getString("id"), b.getString("title"), b.getDouble("gain"), b.getBoolean("mute"), b.getString("status"),
                        b.getJSONArray("devices").strings(), b.getInt("device"),
                        listOf("low", "mid", "high", "hpf", "lpf", "pan", "pad", "max").associateWith { b.getDouble(it) })
                },
                o.getJSONArray("apps").objects { a ->
                    val k = a.getJSONArray("key")
                    App(a.getString("id"), a.getString("title"), a.getDouble("gain"), a.getBoolean("mute"), a.getString("status"),
                        a.getJSONArray("routes").booleans(), a.getBoolean("canRoute"), hex(k.getString(0)), hex(k.getString(1)))
                },
            )
        }
    }
}

private fun hex(s: String) = Color(android.graphics.Color.parseColor(s))
private fun JSONObject.color(name: String) = hex(getString(name))
private fun <T> JSONArray.objects(f: (JSONObject) -> T) = List(length()) { f(getJSONObject(it)) }
private fun JSONArray.strings() = List(length()) { getString(it) }
private fun JSONArray.booleans() = List(length()) { getBoolean(it) }
