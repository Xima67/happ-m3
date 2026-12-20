package com.happm3.vpn

import com.happm3.vpn.model.AppSettings
import com.happm3.vpn.model.Profile
import com.happm3.vpn.update.UpdateManifestParser
import com.happm3.vpn.util.ProfileSorter
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class AppFeaturesTest {

    private fun profile(id: String) = Profile(
        id = id,
        name = id,
        protocol = "vless",
        address = "example.com",
        port = 443,
        outboundJson = "{}",
        rawLink = "vless://$id"
    )

    @Test
    fun sortsByPingWithPendingAndFailuresLast() {
        val list = listOf(profile("a"), profile("b"), profile("c"), profile("d"), profile("e"), profile("f"))
        val pings = mapOf("a" to 120L, "b" to 25L, "c" to -1L, "e" to -2L, "f" to 60L)

        assertEquals(
            listOf("b", "f", "a", "e", "d", "c"),
            ProfileSorter.sort(list, pings, byPing = true).map { it.id }
        )
        assertEquals(
            list.map { it.id },
            ProfileSorter.sort(list, pings, byPing = false).map { it.id }
        )
    }

    @Test
    fun sortsByNameWhenPingSortDisabled() {
        val list = listOf(
            profile("id1").copy(name = "Charlie"),
            profile("id2").copy(name = "alpha"),
            profile("id3").copy(name = "Bravo"),
            profile("id4").copy(name = "alpha")
        )

        assertEquals(
            listOf("id2", "id4", "id3", "id1"),
            ProfileSorter.sort(list, emptyMap(), byPing = false).map { it.id }
        )
    }

    @Test
    fun sortsByPingByDefault() {
        val list = listOf(profile("a"), profile("b"), profile("c"))
        val pings = mapOf("a" to 140L, "b" to 20L, "c" to 75L)

        assertEquals(
            listOf("b", "c", "a"),
            ProfileSorter.sort(list, pings, AppSettings().sortByPing).map { it.id }
        )
    }

    @Test
    fun parsesManifestWithRelativeApkUrl() {
        val manifest = UpdateManifestParser.parse(
            """{"versionCode":3,"versionName":"1.2.0","apkUrl":"files/HappM3.apk","sha256":"ABC123","notes":"Тест"}""",
            "https://updates.example.com/happm3/update.json"
        )

        assertEquals(3L, manifest.versionCode)
        assertEquals("1.2.0", manifest.versionName)
        assertEquals("https://updates.example.com/happm3/files/HappM3.apk", manifest.apkUrl)
        assertEquals("abc123", manifest.sha256)
        assertEquals("Тест", manifest.notes)
    }

    @Test
    fun parsesAbsoluteApkUrlAndOptionalFields() {
        val manifest = UpdateManifestParser.parse(
            """{"versionCode":5,"apkUrl":"https://cdn.example.com/HappM3.apk"}"""
        )

        assertEquals("5", manifest.versionName)
        assertEquals("https://cdn.example.com/HappM3.apk", manifest.apkUrl)
        assertNull(manifest.sha256)
        assertNull(manifest.notes)
    }

    @Test(expected = IllegalArgumentException::class)
    fun rejectsManifestWithoutApkUrl() {
        UpdateManifestParser.parse("""{"versionCode":5}""")
    }
}
