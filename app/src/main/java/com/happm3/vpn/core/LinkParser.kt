package com.happm3.vpn.core

import com.happm3.vpn.model.Profile
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.util.Base64
import java.util.UUID

object LinkParser {

    fun parseLinks(text: String): List<Profile> {
        val content = normalizeContent(text)
        if (content.isBlank()) return emptyList()
        val result = mutableListOf<Profile>()
        val seen = HashSet<String>()
        content.lineSequence().map { it.trim() }.filter { it.isNotEmpty() }.forEach { line ->
            val profile = parseLink(line) ?: return@forEach
            if (seen.add(profile.id)) result.add(profile)
        }
        return result
    }

    fun parseLink(link: String): Profile? {
        val trimmed = link.trim()
        return try {
            when {
                trimmed.startsWith("vless://", ignoreCase = true) -> parseVless(trimmed)
                trimmed.startsWith("vmess://", ignoreCase = true) -> parseVmess(trimmed)
                trimmed.startsWith("trojan://", ignoreCase = true) -> parseTrojan(trimmed)
                trimmed.startsWith("ss://", ignoreCase = true) -> parseShadowsocks(trimmed)
                else -> null
            }
        } catch (e: Exception) {
            null
        }
    }

    private fun normalizeContent(text: String): String {
        val trimmed = text.trim()
        if (trimmed.isEmpty()) return ""
        if (trimmed.contains("://")) return trimmed
        val decoded = decodeBase64(trimmed)
        return if (decoded != null && decoded.contains("://")) decoded else trimmed
    }

    fun decodeBase64(input: String): String? {
        return try {
            val cleaned = input.trim()
                .replace("\r", "").replace("\n", "").replace(" ", "").replace("\t", "")
                .replace('-', '+').replace('_', '/')
            if (cleaned.isEmpty()) return null
            val padded = when (cleaned.length % 4) {
                0 -> cleaned
                2 -> "$cleaned=="
                3 -> "$cleaned="
                else -> return null
            }
            val bytes = Base64.getDecoder().decode(padded)
            String(bytes, Charsets.UTF_8)
        } catch (e: Exception) {
            null
        }
    }

    fun percentDecode(s: String): String {
        if (!s.contains('%')) return s
        val sb = StringBuilder(s.length)
        val bytes = ByteArrayOutputStream()
        var i = 0
        while (i < s.length) {
            val c = s[i]
            if (c == '%' && i + 2 < s.length) {
                val v = s.substring(i + 1, i + 3).toIntOrNull(16)
                if (v != null) {
                    bytes.write(v)
                    i += 3
                    continue
                }
            }
            if (bytes.size() > 0) {
                sb.append(String(bytes.toByteArray(), Charsets.UTF_8))
                bytes.reset()
            }
            sb.append(c)
            i++
        }
        if (bytes.size() > 0) {
            sb.append(String(bytes.toByteArray(), Charsets.UTF_8))
        }
        return sb.toString()
    }

    private fun parseQuery(query: String?): Map<String, String> {
        if (query.isNullOrEmpty()) return emptyMap()
        val map = LinkedHashMap<String, String>()
        query.split('&').forEach { pair ->
            if (pair.isEmpty()) return@forEach
            val idx = pair.indexOf('=')
            val key = if (idx >= 0) pair.substring(0, idx) else pair
            val value = if (idx >= 0) pair.substring(idx + 1) else ""
            map[percentDecode(key)] = percentDecode(value)
        }
        return map
    }

    private data class HostPort(val host: String, val port: Int)

    private fun parseHostPort(s: String, defaultPort: Int): HostPort? {
        val str = s.trim()
        if (str.isEmpty()) return null
        if (str.startsWith("[")) {
            val end = str.indexOf(']')
            if (end < 0) return null
            val host = str.substring(1, end)
            val rest = str.substring(end + 1)
            val port = if (rest.startsWith(":")) {
                rest.substring(1).toIntOrNull()?.takeIf { it in 1..65535 } ?: return null
            } else {
                defaultPort
            }
            return HostPort(host, port)
        }
        val idx = str.lastIndexOf(':')
        if (idx < 0) return HostPort(str, defaultPort)
        if (str.indexOf(':') != idx) return HostPort(str, defaultPort)
        val host = str.substring(0, idx)
        val port = str.substring(idx + 1).toIntOrNull() ?: return null
        if (host.isEmpty() || port !in 1..65535) return null
        return HostPort(host, port)
    }

    private data class LinkParts(
        val userInfo: String,
        val host: String,
        val port: Int,
        val params: Map<String, String>,
        val name: String
    )

    private fun splitLink(link: String, defaultPort: Int): LinkParts? {
        val schemeEnd = link.indexOf("://")
        if (schemeEnd < 0) return null
        var rest = link.substring(schemeEnd + 3)
        var fragment = ""
        val hash = rest.indexOf('#')
        if (hash >= 0) {
            fragment = rest.substring(hash + 1)
            rest = rest.substring(0, hash)
        }
        var query = ""
        val q = rest.indexOf('?')
        if (q >= 0) {
            query = rest.substring(q + 1)
            rest = rest.substring(0, q)
        }
        val at = rest.lastIndexOf('@')
        if (at < 0) return null
        val userInfo = percentDecode(rest.substring(0, at))
        val hostPort = parseHostPort(rest.substring(at + 1), defaultPort) ?: return null
        val name = percentDecode(fragment).trim()
        return LinkParts(userInfo, hostPort.host, hostPort.port, parseQuery(query), name)
    }

    private fun parseVless(link: String): Profile? {
        val parts = splitLink(link, 443) ?: return null
        val uuid = parts.userInfo.trim()
        if (uuid.isEmpty()) return null
        val outbound = OutboundBuilder.vless(uuid, parts.host, parts.port, parts.params) ?: return null
        val name = parts.name.ifBlank { "${parts.host}:${parts.port}" }
        return buildProfile(name, "vless", parts.host, parts.port, outbound, link)
    }

    private fun parseVmess(link: String): Profile? {
        val body = link.substring("vmess://".length).trim().substringBefore('#')
        val decoded = decodeBase64(body) ?: return null
        val json = JSONObject(decoded)
        val host = json.optString("add").trim()
        val port = json.optString("port").trim().toIntOrNull() ?: return null
        val uuid = json.optString("id").trim()
        if (host.isEmpty() || uuid.isEmpty() || port !in 1..65535) return null
        val name = json.optString("ps").trim().ifEmpty { "$host:$port" }
        val outbound = OutboundBuilder.vmess(json) ?: return null
        return buildProfile(name, "vmess", host, port, outbound, link)
    }

    private fun parseTrojan(link: String): Profile? {
        val parts = splitLink(link, 443) ?: return null
        val password = parts.userInfo
        if (password.isEmpty()) return null
        val outbound = OutboundBuilder.trojan(password, parts.host, parts.port, parts.params) ?: return null
        val name = parts.name.ifBlank { "${parts.host}:${parts.port}" }
        return buildProfile(name, "trojan", parts.host, parts.port, outbound, link)
    }

    private fun parseShadowsocks(link: String): Profile? {
        val body = link.substring("ss://".length)
        val hashIdx = body.indexOf('#')
        var main = if (hashIdx >= 0) body.substring(0, hashIdx) else body
        val fragment = if (hashIdx >= 0) percentDecode(body.substring(hashIdx + 1)).trim() else ""
        val queryIdx = main.indexOf('?')
        if (queryIdx >= 0) main = main.substring(0, queryIdx)

        if (!main.contains('@')) {
            val decoded = decodeBase64(main) ?: return null
            val at = decoded.lastIndexOf('@')
            if (at < 0) return null
            val userInfo = decoded.substring(0, at)
            val hp = parseHostPort(decoded.substring(at + 1), 8388) ?: return null
            return buildSs(userInfo, hp, fragment, link)
        }
        val at = main.lastIndexOf('@')
        val rawUser = main.substring(0, at)
        val hp = parseHostPort(main.substring(at + 1), 8388) ?: return null
        var userInfo = percentDecode(rawUser)
        if (!userInfo.contains(':')) {
            val decoded = decodeBase64(rawUser)
            if (decoded != null && decoded.contains(':')) userInfo = decoded
        }
        return buildSs(userInfo, hp, fragment, link)
    }

    private fun buildSs(userInfo: String, hp: HostPort, fragment: String, link: String): Profile? {
        val idx = userInfo.indexOf(':')
        if (idx <= 0) return null
        val method = userInfo.substring(0, idx)
        val password = userInfo.substring(idx + 1)
        val outbound = OutboundBuilder.shadowsocks(method, password, hp.host, hp.port) ?: return null
        val name = fragment.ifBlank { "${hp.host}:${hp.port}" }
        return buildProfile(name, "ss", hp.host, hp.port, outbound, link)
    }

    private fun buildProfile(
        name: String,
        protocol: String,
        address: String,
        port: Int,
        outbound: String,
        rawLink: String
    ): Profile {
        val raw = rawLink.trim()
        val id = UUID.nameUUIDFromBytes(raw.toByteArray(Charsets.UTF_8)).toString()
        return Profile(id, name, protocol, address, port, outbound, raw)
    }
}
