package com.happm3.vpn

import com.happm3.vpn.core.LinkParser
import com.happm3.vpn.core.XrayConfig
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.util.Base64

class LinkParserTest {

    private val vlessReality =
        "vless://11111111-2222-3333-4444-555555555555@example.com:443" +
            "?encryption=none&flow=xtls-rprx-vision&security=reality&sni=www.example.com" +
            "&fp=chrome&pbk=Z84J2IelR9ch3k8VtlVhhs5ycBUlXA7wHBWcBrjqnAw&sid=6ba85179e30d4fc2" +
            "&spx=%2F&type=tcp#%D0%A2%D0%BE%D0%BA%D0%B8%D0%BE"

    private val vlessWs =
        "vless://aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee@ws.example.com:443" +
            "?encryption=none&security=tls&sni=ws.example.com&type=ws&host=ws.example.com" +
            "&path=%2Fpath%3Fed%3D2048#WS%20Server"

    private val trojanLink =
        "trojan://p%40ssw0rd@t.example.com:8443?security=tls&sni=t.example.com&type=grpc" +
            "&serviceName=grpc-svc&mode=multi#Trojan%20gRPC"

    private val ssSip002: String
        get() {
            val user = Base64.getUrlEncoder().withoutPadding()
                .encodeToString("aes-256-gcm:secret".toByteArray(Charsets.UTF_8))
            return "ss://$user@ss.example.com:8388#SS%20Node"
        }

    private val ssLegacy: String
        get() {
            val body = Base64.getEncoder()
                .encodeToString("chacha20-ietf-poly1305:pass@legacy.example.com:443".toByteArray(Charsets.UTF_8))
            return "ss://$body#Legacy"
        }

    private fun vmessLink(): String {
        val json = JSONObject().apply {
            put("v", "2")
            put("ps", "VMess WS")
            put("add", "vm.example.com")
            put("port", "443")
            put("id", "12345678-1234-1234-1234-123456789012")
            put("aid", "0")
            put("scy", "auto")
            put("net", "ws")
            put("type", "none")
            put("host", "vm.example.com")
            put("path", "/vm")
            put("tls", "tls")
            put("sni", "vm.example.com")
            put("fp", "chrome")
        }
        return "vmess://" + Base64.getEncoder().encodeToString(json.toString().toByteArray(Charsets.UTF_8))
    }

    @Test
    fun parsesVlessReality() {
        val p = LinkParser.parseLink(vlessReality)
        assertNotNull(p)
        p!!
        assertEquals("Токио", p.name)
        assertEquals("vless", p.protocol)
        assertEquals("example.com", p.address)
        assertEquals(443, p.port)

        val out = JSONObject(p.outboundJson)
        assertEquals("vless", out.getString("protocol"))
        val user = out.getJSONObject("settings").getJSONArray("vnext")
            .getJSONObject(0).getJSONArray("users").getJSONObject(0)
        assertEquals("11111111-2222-3333-4444-555555555555", user.getString("id"))
        assertEquals("none", user.getString("encryption"))
        assertEquals("xtls-rprx-vision", user.getString("flow"))

        val stream = out.getJSONObject("streamSettings")
        assertEquals("tcp", stream.getString("network"))
        assertEquals("reality", stream.getString("security"))
        val reality = stream.getJSONObject("realitySettings")
        assertEquals("www.example.com", reality.getString("serverName"))
        assertEquals("chrome", reality.getString("fingerprint"))
        assertEquals("Z84J2IelR9ch3k8VtlVhhs5ycBUlXA7wHBWcBrjqnAw", reality.getString("publicKey"))
        assertEquals("6ba85179e30d4fc2", reality.getString("shortId"))
        assertEquals("/", reality.getString("spiderX"))
    }

    @Test
    fun parsesVlessWsTls() {
        val p = LinkParser.parseLink(vlessWs)
        assertNotNull(p)
        p!!
        assertEquals("WS Server", p.name)
        assertEquals(443, p.port)
        val stream = JSONObject(p.outboundJson).getJSONObject("streamSettings")
        assertEquals("ws", stream.getString("network"))
        assertEquals("tls", stream.getString("security"))
        assertEquals("ws.example.com", stream.getJSONObject("tlsSettings").getString("serverName"))
        assertEquals("/path?ed=2048", stream.getJSONObject("wsSettings").getString("path"))
        assertEquals("ws.example.com", stream.getJSONObject("wsSettings").getString("host"))
    }

    @Test
    fun parsesTrojanGrpc() {
        val p = LinkParser.parseLink(trojanLink)
        assertNotNull(p)
        p!!
        assertEquals("Trojan gRPC", p.name)
        assertEquals("trojan", p.protocol)
        assertEquals(8443, p.port)
        val out = JSONObject(p.outboundJson)
        assertEquals("trojan", out.getString("protocol"))
        val server = out.getJSONObject("settings").getJSONArray("servers").getJSONObject(0)
        assertEquals("p@ssw0rd", server.getString("password"))
        assertEquals("t.example.com", server.getString("address"))
        val stream = out.getJSONObject("streamSettings")
        assertEquals("grpc", stream.getString("network"))
        assertEquals("tls", stream.getString("security"))
        val grpc = stream.getJSONObject("grpcSettings")
        assertEquals("grpc-svc", grpc.getString("serviceName"))
        assertTrue(grpc.getBoolean("multiMode"))
    }

    @Test
    fun parsesVmess() {
        val p = LinkParser.parseLink(vmessLink())
        assertNotNull(p)
        p!!
        assertEquals("VMess WS", p.name)
        assertEquals("vmess", p.protocol)
        assertEquals("vm.example.com", p.address)
        assertEquals(443, p.port)
        val out = JSONObject(p.outboundJson)
        assertEquals("vmess", out.getString("protocol"))
        val user = out.getJSONObject("settings").getJSONArray("vnext")
            .getJSONObject(0).getJSONArray("users").getJSONObject(0)
        assertEquals("12345678-1234-1234-1234-123456789012", user.getString("id"))
        assertEquals(0, user.getInt("alterId"))
        assertEquals("auto", user.getString("security"))
        val stream = out.getJSONObject("streamSettings")
        assertEquals("ws", stream.getString("network"))
        assertEquals("tls", stream.getString("security"))
        assertEquals("/vm", stream.getJSONObject("wsSettings").getString("path"))
        assertEquals("vm.example.com", stream.getJSONObject("wsSettings").getString("host"))
    }

    @Test
    fun parsesShadowsocksBothForms() {
        val sip = LinkParser.parseLink(ssSip002)
        assertNotNull(sip)
        sip!!
        assertEquals("SS Node", sip.name)
        assertEquals("ss", sip.protocol)
        assertEquals("ss.example.com", sip.address)
        assertEquals(8388, sip.port)
        val server = JSONObject(sip.outboundJson).getJSONObject("settings")
            .getJSONArray("servers").getJSONObject(0)
        assertEquals("aes-256-gcm", server.getString("method"))
        assertEquals("secret", server.getString("password"))

        val legacy = LinkParser.parseLink(ssLegacy)
        assertNotNull(legacy)
        legacy!!
        assertEquals("Legacy", legacy.name)
        assertEquals("legacy.example.com", legacy.address)
        assertEquals(443, legacy.port)
        val server2 = JSONObject(legacy.outboundJson).getJSONObject("settings")
            .getJSONArray("servers").getJSONObject(0)
        assertEquals("chacha20-ietf-poly1305", server2.getString("method"))
        assertEquals("pass", server2.getString("password"))
    }

    @Test
    fun parsesBase64SubscriptionAndDeduplicates() {
        val lines = listOf(
            vlessReality,
            vlessWs,
            vmessLink(),
            trojanLink,
            ssSip002,
            ssLegacy,
            vlessReality,
            "not a link"
        )
        val plain = lines.joinToString("\n")
        val encoded = Base64.getEncoder().encodeToString(plain.toByteArray(Charsets.UTF_8))

        val fromB64 = LinkParser.parseLinks(encoded)
        assertEquals(6, fromB64.size)
        assertEquals(6, fromB64.map { it.id }.toSet().size)
        assertEquals(fromB64.map { it.id }, LinkParser.parseLinks(plain).map { it.id })
    }

    @Test
    fun rejectsInvalidLinks() {
        assertNull(LinkParser.parseLink("http://example.com"))
        assertNull(LinkParser.parseLink("vless://"))
        assertNull(LinkParser.parseLink("vless://uuid@example.com:notaport"))
        assertNull(LinkParser.parseLink("trojan://@example.com:443"))
        assertNull(LinkParser.parseLink("ss://" + Base64.getEncoder().encodeToString("garbage".toByteArray())))
        assertTrue(LinkParser.parseLinks("   ").isEmpty())
        assertTrue(LinkParser.parseLinks("just some text").isEmpty())
    }

    @Test
    fun percentDecodingKeepsPlus() {
        assertEquals("a+b c", LinkParser.percentDecode("a+b%20c"))
        assertEquals("Токио", LinkParser.percentDecode("%D0%A2%D0%BE%D0%BA%D0%B8%D0%BE"))
    }

    @Test
    fun buildsVpnConfig() {
        val p = LinkParser.parseLink(vlessReality)!!
        val config = JSONObject(XrayConfig.buildVpnConfig(p.outboundJson, 1400))
        val inbound = config.getJSONArray("inbounds").getJSONObject(0)
        assertEquals("tun", inbound.getString("protocol"))
        assertEquals("tun", inbound.getString("tag"))
        assertEquals(1400, inbound.getJSONObject("settings").getInt("MTU"))
        val outbounds = config.getJSONArray("outbounds")
        assertEquals("proxy", outbounds.getJSONObject(0).getString("tag"))
        assertEquals("vless", outbounds.getJSONObject(0).getString("protocol"))
        val tags = (0 until outbounds.length()).map { outbounds.getJSONObject(it).getString("tag") }
        assertTrue(tags.containsAll(listOf("proxy", "direct", "block", "dns-out")))
        assertTrue(config.getJSONObject("policy").getJSONObject("system").getBoolean("statsOutboundUplink"))
        assertTrue(config.getJSONObject("routing").getJSONArray("rules").length() >= 3)
        assertTrue(config.getJSONObject("dns").getJSONArray("servers").length() >= 1)
    }

    @Test
    fun buildsDelayTestConfig() {
        val p = LinkParser.parseLink(trojanLink)!!
        val config = JSONObject(XrayConfig.buildDelayTestConfig(p.outboundJson))
        val outbounds = config.getJSONArray("outbounds")
        assertEquals(1, outbounds.length())
        assertEquals("proxy", outbounds.getJSONObject(0).getString("tag"))
        assertEquals("trojan", outbounds.getJSONObject(0).getString("protocol"))
    }

    @Test
    fun writesSampleConfigsForXrayValidation() {
        val dir = File("build/xray-samples")
        dir.mkdirs()
        val profiles = listOf(
            "01-vless-reality" to LinkParser.parseLink(vlessReality)!!,
            "02-vless-ws" to LinkParser.parseLink(vlessWs)!!,
            "03-vmess-ws" to LinkParser.parseLink(vmessLink())!!,
            "04-trojan-grpc" to LinkParser.parseLink(trojanLink)!!,
            "05-ss-sip002" to LinkParser.parseLink(ssSip002)!!,
            "06-ss-legacy" to LinkParser.parseLink(ssLegacy)!!
        )
        profiles.forEach { (name, profile) ->
            File(dir, "$name.json").writeText(XrayConfig.buildVpnConfig(profile.outboundJson, 1500), Charsets.UTF_8)
            File(dir, "$name-probe.json").writeText(XrayConfig.buildDelayTestConfig(profile.outboundJson), Charsets.UTF_8)
        }
        assertTrue(dir.listFiles()!!.isNotEmpty())
    }
}
