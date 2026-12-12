package com.jayfunc.carpecast

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class AndroidManifestTest {
    @Test
    fun mediaSyncServiceUsesConnectedDeviceForegroundType() {
        val manifest = readManifest()

        assertTrue(manifest.contains("android:foregroundServiceType=\"connectedDevice\""))
        assertTrue(manifest.contains("android.permission.FOREGROUND_SERVICE_CONNECTED_DEVICE"))
        assertTrue(manifest.contains("android.permission.CHANGE_WIFI_STATE"))
        assertFalse(manifest.contains("android.permission.FOREGROUND_SERVICE_DATA_SYNC"))
        assertFalse(manifest.contains("android:foregroundServiceType=\"dataSync\""))
    }

    private fun readManifest(): String {
        val candidates = listOf(
            File("src/main/AndroidManifest.xml"),
            File("app/src/main/AndroidManifest.xml"),
            File("../app/src/main/AndroidManifest.xml"),
        )
        val manifest = candidates.firstOrNull { it.isFile }
            ?: error("AndroidManifest.xml not found from ${File(".").absolutePath}")
        return manifest.readText()
    }
}
