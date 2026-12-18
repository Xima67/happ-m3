package com.happm3.vpn.core

import org.json.JSONArray
import org.json.JSONObject

object OutboundBuilder {

    private fun parseBool(v: String?): Boolean = v == "1" || v.equals("true", ignoreCase = true)

    private fun baseOutbound(protocol: String): JSONObject = JSONObject().apply {
        put("tag", "proxy")
        put("protocol", protocol)
        put("mux", JSONObject().put("enabled", false))
    }

    fun vless(uuid: String, address: String, port: Int, params: Map<String, String>): String? {
        return try {
            val user = JSONObject().apply {
                put("id", uuid)
                put("encryption", params["encryption"]?.takeIf { it.isNotBlank() } ?: "none")
                params["flow"]?.takeIf { it.isNotBlank() }?.let { put("flow", it) }
                put("level", 0)
            }
            val outbound = baseOutbound("vless")
            outbound.put("settings", JSONObject().put("vnext", JSONArray().put(
                JSONObject().apply {
                    put("address", address)
                    put("port", port)
                    put("users", JSONArray().put(user))
                }
            )))
            outbound.put("streamSettings", streamSettings(params, defaultSecurity = "none", address = address))
            outbound.toString()
        } catch (e: Exception) {
            null
        }
    }

    fun vmess(json: JSONObject): String? {
        return try {
            val address = json.optString("add").trim()
            val port = json.optString("port").trim().toIntOrNull() ?: return null
            val uuid = json.optString("id").trim()
            if (address.isEmpty() || uuid.isEmpty() || port !in 1..65535) return null
            val params = HashMap<String, String>()
            json.optString("net").trim().takeIf { it.isNotEmpty() }?.let { params["type"] = it }
            json.optString("type").trim().takeIf { it.isNotEmpty() }?.let { params["headerType"] = it }
            json.optString("host").trim().takeIf { it.isNotEmpty() }?.let { params["host"] = it }
            json.optString("path").trim().takeIf { it.isNotEmpty() }?.let { params["path"] = it }
            json.optString("tls").trim().takeIf { it.isNotEmpty() }?.let { params["security"] = it }
            json.optString("sni").trim().takeIf { it.isNotEmpty() }?.let { params["sni"] = it }
            json.optString("alpn").trim().takeIf { it.isNotEmpty() }?.let { params["alpn"] = it }
            json.optString("fp").trim().takeIf { it.isNotEmpty() }?.let { params["fp"] = it }
            json.optString("scy").trim().takeIf { it.isNotEmpty() }?.let { params["scy"] = it }
            json.optString("aid").trim().takeIf { it.isNotEmpty() }?.let { params["aid"] = it }
            val user = JSONObject().apply {
                put("id", uuid)
                put("alterId", params["aid"]?.toIntOrNull() ?: 0)
                put("security", params["scy"]?.takeIf { it.isNotBlank() } ?: "auto")
                put("level", 0)
            }
            val outbound = baseOutbound("vmess")
            outbound.put("settings", JSONObject().put("vnext", JSONArray().put(
                JSONObject().apply {
                    put("address", address)
                    put("port", port)
                    put("users", JSONArray().put(user))
                }
            )))
            outbound.put("streamSettings", streamSettings(params, defaultSecurity = "none", address = address))
            outbound.toString()
        } catch (e: Exception) {
            null
        }
    }

    fun trojan(password: String, address: String, port: Int, params: Map<String, String>): String? {
        return try {
            val outbound = baseOutbound("trojan")
            outbound.put("settings", JSONObject().put("servers", JSONArray().put(
                JSONObject().apply {
                    put("address", address)
                    put("port", port)
                    put("password", password)
                    params["flow"]?.takeIf { it.isNotBlank() }?.let { put("flow", it) }
                }
            )))
            outbound.put("streamSettings", streamSettings(params, defaultSecurity = "tls", address = address))
            outbound.toString()
        } catch (e: Exception) {
            null
        }
    }

    fun shadowsocks(method: String, password: String, address: String, port: Int): String? {
        return try {
            if (method.isBlank() || address.isBlank() || port !in 1..65535) return null
            val outbound = baseOutbound("shadowsocks")
            outbound.put("settings", JSONObject().put("servers", JSONArray().put(
                JSONObject().apply {
                    put("address", address)
                    put("port", port)
                    put("method", method)
                    put("password", password)
                }
            )))
            outbound.put("streamSettings", JSONObject().put("network", "tcp"))
            outbound.toString()
        } catch (e: Exception) {
            null
        }
    }

    private fun streamSettings(params: Map<String, String>, defaultSecurity: String, address: String): JSONObject {
        val stream = JSONObject()
        val networkRaw = params["type"]?.trim()?.lowercase().orEmpty().ifEmpty { "tcp" }
        val network = when (networkRaw) {
            "tcp", "raw" -> "tcp"
            "http", "h2" -> "h2"
            else -> networkRaw
        }
        stream.put("network", network)

        when (network) {
            "tcp" -> {
                val headerType = params["headerType"]?.trim()?.lowercase().orEmpty().let {
                    if (it.isEmpty() || it == "none") "" else it
                }
                val tcp = JSONObject()
                if (headerType == "http") {
                    val request = JSONObject()
                    request.put("path", JSONArray().put(params["path"]?.takeIf { it.isNotBlank() } ?: "/"))
                    params["host"]?.takeIf { it.isNotBlank() }?.let { host ->
                        request.put("headers", JSONObject().put("Host", JSONArray().put(host)))
                    }
                    tcp.put("header", JSONObject().put("type", "http").put("request", request))
                } else if (headerType.isNotEmpty()) {
                    tcp.put("header", JSONObject().put("type", headerType))
                }
                stream.put("tcpSettings", tcp)
            }
            "kcp" -> {
                val kcp = JSONObject()
                val headerType = params["headerType"]?.trim().orEmpty().let {
                    if (it.isEmpty() || it == "none") "" else it
                }
                if (headerType.isNotEmpty()) {
                    val header = JSONObject().put("type", headerType)
                    if (headerType == "dns" && !params["host"].isNullOrBlank()) {
                        header.put("host", params["host"])
                    }
                    kcp.put("header", header)
                }
                params["seed"]?.takeIf { it.isNotBlank() }?.let { kcp.put("seed", it) }
                stream.put("kcpSettings", kcp)
            }
            "ws" -> {
                val ws = JSONObject()
                ws.put("path", params["path"]?.takeIf { it.isNotBlank() } ?: "/")
                params["host"]?.takeIf { it.isNotBlank() }?.let { ws.put("host", it) }
                stream.put("wsSettings", ws)
            }
            "httpupgrade" -> {
                val hu = JSONObject()
                hu.put("path", params["path"]?.takeIf { it.isNotBlank() } ?: "/")
                params["host"]?.takeIf { it.isNotBlank() }?.let { hu.put("host", it) }
                stream.put("httpupgradeSettings", hu)
            }
            "xhttp" -> {
                val xh = JSONObject()
                xh.put("path", params["path"]?.takeIf { it.isNotBlank() } ?: "/")
                params["host"]?.takeIf { it.isNotBlank() }?.let { xh.put("host", it) }
                params["mode"]?.takeIf { it.isNotBlank() }?.let { xh.put("mode", it) }
                stream.put("xhttpSettings", xh)
            }
            "h2" -> {
                val http = JSONObject()
                val host = params["host"]?.takeIf { it.isNotBlank() }
                if (host != null) {
                    http.put("host", JSONArray(host.split(',').map { it.trim() }.filter { it.isNotEmpty() }))
                }
                http.put("path", params["path"]?.takeIf { it.isNotBlank() } ?: "/")
                stream.put("httpSettings", http)
            }
            "grpc" -> {
                val grpc = JSONObject()
                grpc.put("serviceName", params["serviceName"] ?: "")
                grpc.put("multiMode", params["mode"]?.equals("multi", ignoreCase = true) == true)
                params["authority"]?.takeIf { it.isNotBlank() }?.let { grpc.put("authority", it) }
                stream.put("grpcSettings", grpc)
            }
        }

        val security = params["security"]?.trim()?.lowercase().orEmpty().ifEmpty { defaultSecurity }
        if (security == "tls" || security == "reality" || security == "xtls") {
            val sec = if (security == "xtls") "tls" else security
            stream.put("security", sec)
            val explicitSni = params["sni"]?.takeIf { it.isNotBlank() }
            val hostSni = params["host"]?.split(',')?.firstOrNull()?.trim()?.takeIf { it.isNotBlank() }
                ?: params["authority"]?.takeIf { it.isNotBlank() }
            val serverName = explicitSni ?: hostSni ?: address.takeIf { !isIpLiteral(it) }
            if (sec == "tls") {
                val tls = JSONObject()
                tls.put("allowInsecure", parseBool(params["allowInsecure"]) || parseBool(params["insecure"]))
                serverName?.let { tls.put("serverName", it) }
                params["fp"]?.takeIf { it.isNotBlank() }?.let { tls.put("fingerprint", it) }
                val alpn = params["alpn"]?.split(',')?.map { it.trim() }?.filter { it.isNotEmpty() }
                if (!alpn.isNullOrEmpty()) tls.put("alpn", JSONArray(alpn))
                stream.put("tlsSettings", tls)
            } else {
                val reality = JSONObject()
                serverName?.let { reality.put("serverName", it) }
                reality.put("fingerprint", params["fp"]?.takeIf { it.isNotBlank() } ?: "chrome")
                params["pbk"]?.takeIf { it.isNotBlank() }?.let { reality.put("publicKey", it) }
                params["sid"]?.let { reality.put("shortId", it) }
                params["spx"]?.takeIf { it.isNotBlank() }?.let { reality.put("spiderX", it) }
                stream.put("realitySettings", reality)
            }
        } else if (security.isNotEmpty()) {
            stream.put("security", security)
        }
        return stream
    }

    private fun isIpLiteral(s: String): Boolean {
        if (s.contains(':')) return true
        val parts = s.split('.')
        return parts.size == 4 && parts.all { part -> part.toIntOrNull()?.let { it in 0..255 } == true }
    }
}
