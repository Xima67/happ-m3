package com.happm3.vpn.model

data class Profile(
    val id: String,
    val name: String,
    val protocol: String,
    val address: String,
    val port: Int,
    val outboundJson: String,
    val rawLink: String
)

data class AppSettings(
    val seedColor: Int = 0xFF6750A4.toInt(),
    val themeMode: String = "system",
    val dynamicColor: Boolean = false,
    val liquidGlass: Boolean = false,
    val mtu: Int = 1500,
    val selectedId: String? = null,
    val subscriptionUrl: String? = null,
    val sortByPing: Boolean = true,
    val updateUrl: String? = DEFAULT_UPDATE_URL,
    val autoCheckUpdates: Boolean = true
) {
    companion object {
        const val DEFAULT_UPDATE_URL = "https://xima67.github.io/happ-m3/update.json"
    }
}
