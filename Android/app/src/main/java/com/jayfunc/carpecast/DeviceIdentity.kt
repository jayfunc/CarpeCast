package com.jayfunc.carpecast

import android.content.Context
import java.util.UUID

object DeviceIdentity {
    private const val PREFS = "settings"
    private const val KEY = "device_id"

    fun getOrCreate(context: Context): String {
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        val existing = prefs.getString(KEY, null)
        if (!existing.isNullOrBlank()) {
            return existing
        }

        val id = UUID.randomUUID().toString()
        prefs.edit().putString(KEY, id).apply()
        return id
    }
}
