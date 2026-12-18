package com.happm3.vpn.update

import org.json.JSONObject
import java.net.URI

data class UpdateManifest(
    val versionCode: Long,
    val versionName: String,
    val apkUrl: String,
    val sha256: String? = null,
    val notes: String? = null
)

object UpdateManifestParser {

    fun parse(json: String, baseUrl: String? = null): UpdateManifest {
        val obj = JSONObject(json.trim())
        val versionCode = obj.optLong("versionCode", 0L)
        require(versionCode > 0L) { "В файле обновления не указан versionCode" }
        val versionName = text(obj, "versionName").ifEmpty { versionCode.toString() }
        val rawApkUrl = text(obj, "apkUrl")
        require(rawApkUrl.isNotEmpty()) { "В файле обновления не указан apkUrl" }
        val apkUrl = resolveUrl(baseUrl, rawApkUrl)
        require(isHttpUrl(apkUrl)) { "Ссылка на APK должна начинаться с http:// или https://" }
        val sha256 = text(obj, "sha256").lowercase().ifEmpty { null }
        val notes = text(obj, "notes").ifEmpty { null }
        return UpdateManifest(versionCode, versionName, apkUrl, sha256, notes)
    }

    fun resolveUrl(baseUrl: String?, ref: String): String {
        val uri = URI(ref.trim())
        if (uri.isAbsolute) return uri.toString()
        requireNotNull(baseUrl) { "Не удалось определить адрес APK" }
        return URI(baseUrl).resolve(uri).toString()
    }

    fun isHttpUrl(url: String): Boolean {
        val uri = try {
            URI(url)
        } catch (_: Exception) {
            return false
        }
        val scheme = uri.scheme?.lowercase()
        return (scheme == "http" || scheme == "https") && !uri.host.isNullOrBlank()
    }

    private fun text(obj: JSONObject, key: String): String =
        if (obj.isNull(key)) "" else obj.optString(key).trim()
}
