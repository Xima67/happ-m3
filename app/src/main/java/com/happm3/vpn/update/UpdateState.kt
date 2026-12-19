package com.happm3.vpn.update

data class UpdateUiState(
    val checking: Boolean = false,
    val available: UpdateManifest? = null,
    val downloading: Boolean = false,
    val progress: Float? = null,
    val error: String? = null,
    val localApkPath: String? = null,
    val autoUpdate: Boolean = false
)
