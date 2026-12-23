package com.happm3.vpn.core

import android.content.Context
import com.happm3.vpn.model.AppSettings
import com.happm3.vpn.model.Profile
import org.json.JSONArray
import org.json.JSONObject

object Prefs {
    private const val NAME = "happ_m3"
    private const val KEY_PROFILES = "profiles"
    private const val KEY_SETTINGS = "settings"

    fun loadProfiles(context: Context): List<Profile> {
        val raw = prefs(context).getString(KEY_PROFILES, null) ?: return emptyList()
        return try {
            val arr = JSONArray(raw)
            (0 until arr.length()).mapNotNull { i ->
                val o = arr.optJSONObject(i) ?: return@mapNotNull null
                Profile(
                    id = o.optString("id"),
                    name = o.optString("name"),
                    protocol = o.optString("protocol"),
                    address = o.optString("address"),
                    port = o.optInt("port"),
                    outboundJson = o.optString("outbound"),
                    rawLink = o.optString("raw")
                )
            }
        } catch (e: Exception) {
            emptyList()
        }
    }

    fun saveProfiles(context: Context, profiles: List<Profile>) {
        val arr = JSONArray()
        profiles.forEach { p ->
            arr.put(JSONObject().apply {
                put("id", p.id)
                put("name", p.name)
                put("protocol", p.protocol)
                put("address", p.address)
                put("port", p.port)
                put("outbound", p.outboundJson)
                put("raw", p.rawLink)
            })
        }
        prefs(context).edit().putString(KEY_PROFILES, arr.toString()).apply()
    }

    fun loadSettings(context: Context): AppSettings {
        val raw = prefs(context).getString(KEY_SETTINGS, null) ?: return AppSettings()
        return try {
            val o = JSONObject(raw)
            val migratedGlass = o.optBoolean("glassV2", false)
            val settings = AppSettings(
                seedColor = o.optInt("seedColor", 0xFF6750A4.toInt()),
                themeMode = o.optString("themeMode", "system"),
                dynamicColor = o.optBoolean("dynamicColor", false),
                liquidGlass = if (migratedGlass) o.optBoolean("liquidGlass", true) else true,
                mtu = o.optInt("mtu", 1500),
                selectedId = if (o.isNull("selectedId")) null else o.optString("selectedId").ifEmpty { null },
                subscriptionUrl = if (o.isNull("subscriptionUrl")) null else o.optString("subscriptionUrl").ifEmpty { null },
                sortByPing = if (o.has("sortByPingSet")) o.optBoolean("sortByPing", true) else true,
                updateUrl = when {
                    !o.has("updateUrl") -> AppSettings.DEFAULT_UPDATE_URL
                    o.isNull("updateUrl") -> null
                    else -> o.optString("updateUrl").ifEmpty { null }
                },
                autoCheckUpdates = o.optBoolean("autoCheckUpdates", true)
            )
            if (!migratedGlass) saveSettings(context, settings)
            settings
        } catch (e: Exception) {
            AppSettings()
        }
    }

    fun saveSettings(context: Context, s: AppSettings) {
        val o = JSONObject().apply {
            put("seedColor", s.seedColor)
            put("themeMode", s.themeMode)
            put("dynamicColor", s.dynamicColor)
            put("liquidGlass", s.liquidGlass)
            put("glassV2", true)
            put("mtu", s.mtu)
            put("selectedId", s.selectedId ?: JSONObject.NULL)
            put("subscriptionUrl", s.subscriptionUrl ?: JSONObject.NULL)
            put("sortByPing", s.sortByPing)
            put("sortByPingSet", true)
            put("updateUrl", s.updateUrl ?: JSONObject.NULL)
            put("autoCheckUpdates", s.autoCheckUpdates)
        }
        prefs(context).edit().putString(KEY_SETTINGS, o.toString()).apply()
    }

    private fun prefs(context: Context) = context.getSharedPreferences(NAME, Context.MODE_PRIVATE)
}
