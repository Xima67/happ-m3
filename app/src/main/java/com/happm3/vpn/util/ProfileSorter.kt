package com.happm3.vpn.util

import com.happm3.vpn.model.Profile

object ProfileSorter {
    private const val PING_PENDING = -2L

    fun sort(profiles: List<Profile>, pings: Map<String, Long>, byPing: Boolean): List<Profile> {
        if (!byPing) return profiles
        return profiles.sortedWith(
            compareBy<Profile> { rank(pings[it.id]) }
                .thenBy { pings[it.id]?.takeIf { ping -> ping >= 0L } ?: Long.MAX_VALUE }
        )
    }

    private fun rank(ping: Long?): Int = when {
        ping == null -> 2
        ping == PING_PENDING -> 1
        ping < 0L -> 4
        else -> 0
    }
}
