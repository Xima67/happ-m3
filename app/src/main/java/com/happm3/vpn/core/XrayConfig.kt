package com.happm3.vpn.core

import org.json.JSONArray
import org.json.JSONObject

object XrayConfig {

    private const val TUN_TAG = "tun"
    const val PROXY_TAG = "proxy"

    fun buildVpnConfig(proxyOutboundJson: String, mtu: Int): String {
        val proxy = JSONObject(proxyOutboundJson)
        proxy.put("tag", PROXY_TAG)

        val config = JSONObject()
        config.put("log", JSONObject().put("loglevel", "warning"))
        config.put("stats", JSONObject())
        config.put("policy", JSONObject().apply {
            put("levels", JSONObject().put("8", JSONObject().apply {
                put("handshake", 4)
                put("connIdle", 300)
                put("uplinkOnly", 1)
                put("downlinkOnly", 1)
            }))
            put("system", JSONObject().apply {
                put("statsOutboundUplink", true)
                put("statsOutboundDownlink", true)
            })
        })

        val tunInbound = JSONObject().apply {
            put("tag", TUN_TAG)
            put("protocol", "tun")
            put("settings", JSONObject().apply {
                put("name", "xray0")
                put("MTU", mtu)
                put("userLevel", 8)
            })
            put("sniffing", JSONObject().apply {
                put("enabled", true)
                put("destOverride", JSONArray().put("http").put("tls").put("quic"))
            })
        }
        config.put("inbounds", JSONArray().put(tunInbound))

        val outbounds = JSONArray()
        outbounds.put(proxy)
        outbounds.put(JSONObject().apply {
            put("tag", "direct")
            put("protocol", "freedom")
            put("streamSettings", JSONObject().put("sockopt", JSONObject().put("domainStrategy", "UseIP")))
        })
        outbounds.put(JSONObject().apply {
            put("tag", "block")
            put("protocol", "blackhole")
            put("settings", JSONObject().put("response", JSONObject().put("type", "http")))
        })
        outbounds.put(JSONObject().apply {
            put("tag", "dns-out")
            put("protocol", "dns")
        })
        config.put("outbounds", outbounds)

        config.put("routing", JSONObject().apply {
            put("domainStrategy", "AsIs")
            put("rules", JSONArray().apply {
                put(JSONObject().apply {
                    put("type", "field")
                    put("inboundTag", JSONArray().put(TUN_TAG))
                    put("port", "53")
                    put("outboundTag", "dns-out")
                })
                put(JSONObject().apply {
                    put("type", "field")
                    put("ip", JSONArray().apply {
                        listOf(
                            "10.0.0.0/8",
                            "172.16.0.0/12",
                            "192.168.0.0/16",
                            "127.0.0.0/8",
                            "169.254.0.0/16",
                            "100.64.0.0/10",
                            "224.0.0.0/4",
                            "::1/128",
                            "fc00::/7",
                            "fe80::/10",
                            "ff00::/8"
                        ).forEach { put(it) }
                    })
                    put("outboundTag", "direct")
                })
                put(JSONObject().apply {
                    put("type", "field")
                    put("inboundTag", JSONArray().put(TUN_TAG))
                    put("outboundTag", PROXY_TAG)
                })
            })
        })

        config.put("dns", JSONObject().apply {
            put("hosts", JSONObject().apply {
                put("dns.google", "8.8.8.8")
                put("cloudflare-dns.com", "1.1.1.1")
                put("one.one.one.one", "1.1.1.1")
            })
            put("servers", JSONArray()
                .put("https://1.1.1.1/dns-query")
                .put("https://8.8.8.8/dns-query"))
        })

        return config.toString()
    }

    fun buildDelayTestConfig(proxyOutboundJson: String): String {
        val proxy = JSONObject(proxyOutboundJson)
        proxy.put("tag", PROXY_TAG)
        return JSONObject()
            .put("log", JSONObject().put("loglevel", "warning"))
            .put("outbounds", JSONArray().put(proxy))
            .toString()
    }
}
