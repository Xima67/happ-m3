package com.happm3.vpn.util

import android.graphics.Bitmap

fun createGlassBackground(source: Bitmap, maxDim: Int = 900, radius: Int = 24): Bitmap {
    val sourceMax = maxOf(source.width, source.height).coerceAtLeast(1)
    val scale = minOf(1f, maxDim.toFloat() / sourceMax)
    val width = (source.width * scale).toInt().coerceAtLeast(1)
    val height = (source.height * scale).toInt().coerceAtLeast(1)
    val scaled = if (width == source.width && height == source.height) {
        source.copy(Bitmap.Config.ARGB_8888, false)
    } else {
        Bitmap.createScaledBitmap(source, width, height, true)
    }
    val target = if (scaled.config == Bitmap.Config.ARGB_8888) {
        scaled
    } else {
        scaled.copy(Bitmap.Config.ARGB_8888, false).also { scaled.recycle() }
    }
    val pixels = IntArray(width * height)
    target.getPixels(pixels, 0, width, 0, 0, width, height)
    boxBlur(pixels, width, height, radius)
    target.setPixels(pixels, 0, width, 0, 0, width, height)
    return target
}

private fun boxBlur(pixels: IntArray, width: Int, height: Int, radius: Int) {
    if (radius <= 0) return
    val temp = IntArray(pixels.size)
    blurHorizontal(pixels, temp, width, height, radius)
    blurVertical(temp, pixels, width, height, radius)
}

private fun blurHorizontal(src: IntArray, dst: IntArray, width: Int, height: Int, radius: Int) {
    val div = radius * 2 + 1
    val maxX = width - 1
    for (y in 0 until height) {
        val row = y * width
        var aSum = 0
        var rSum = 0
        var gSum = 0
        var bSum = 0
        for (i in -radius..radius) {
            val p = src[row + i.coerceIn(0, maxX)]
            aSum += (p ushr 24) and 0xFF
            rSum += (p ushr 16) and 0xFF
            gSum += (p ushr 8) and 0xFF
            bSum += p and 0xFF
        }
        for (x in 0 until width) {
            dst[row + x] = ((aSum / div) shl 24) or
                ((rSum / div) shl 16) or
                ((gSum / div) shl 8) or
                (bSum / div)
            val out = src[row + (x - radius).coerceIn(0, maxX)]
            val incoming = src[row + (x + radius + 1).coerceIn(0, maxX)]
            aSum += ((incoming ushr 24) and 0xFF) - ((out ushr 24) and 0xFF)
            rSum += ((incoming ushr 16) and 0xFF) - ((out ushr 16) and 0xFF)
            gSum += ((incoming ushr 8) and 0xFF) - ((out ushr 8) and 0xFF)
            bSum += (incoming and 0xFF) - (out and 0xFF)
        }
    }
}

private fun blurVertical(src: IntArray, dst: IntArray, width: Int, height: Int, radius: Int) {
    val div = radius * 2 + 1
    val maxY = height - 1
    for (x in 0 until width) {
        var aSum = 0
        var rSum = 0
        var gSum = 0
        var bSum = 0
        for (i in -radius..radius) {
            val p = src[i.coerceIn(0, maxY) * width + x]
            aSum += (p ushr 24) and 0xFF
            rSum += (p ushr 16) and 0xFF
            gSum += (p ushr 8) and 0xFF
            bSum += p and 0xFF
        }
        for (y in 0 until height) {
            dst[y * width + x] = ((aSum / div) shl 24) or
                ((rSum / div) shl 16) or
                ((gSum / div) shl 8) or
                (bSum / div)
            val out = src[(y - radius).coerceIn(0, maxY) * width + x]
            val incoming = src[(y + radius + 1).coerceIn(0, maxY) * width + x]
            aSum += ((incoming ushr 24) and 0xFF) - ((out ushr 24) and 0xFF)
            rSum += ((incoming ushr 16) and 0xFF) - ((out ushr 16) and 0xFF)
            gSum += ((incoming ushr 8) and 0xFF) - ((out ushr 8) and 0xFF)
            bSum += (incoming and 0xFF) - (out and 0xFF)
        }
    }
}
