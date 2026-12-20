package com.happm3.vpn.util

import com.happm3.vpn.model.Profile
import java.text.Collator

object ProfileSorter {
    private const val PING_PENDING = -2L

    fun sort(profiles: List<Profile>, pings: Map<String, Long>, byPing: Boolean): List<Profile> {
        if (!byPing) {
            val collator = Collator.getInstance().apply { strength = Collator.PRIMARY }
            return profiles.sortedWith { a, b ->
                val byName = collator.compare(a.name, b.name)
                if (byName != 0) byName else a.id.compareTo(b.id)
            }
        }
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
