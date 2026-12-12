package com.jayfunc.carpecast

import android.os.Build
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.ExperimentalMaterial3ExpressiveApi
import androidx.compose.material3.MaterialExpressiveTheme
import androidx.compose.material3.MotionScheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext

// Fallback scheme derived from the teal accent in the CarpeCast logo.
private val CarpeLightColors = lightColorScheme(
    primary = Color(0xFF00687A),
    onPrimary = Color(0xFFFFFFFF),
    primaryContainer = Color(0xFFA6EFFF),
    onPrimaryContainer = Color(0xFF001F26),
    inversePrimary = Color(0xFF4CD7F0),
    secondary = Color(0xFF4B6268),
    onSecondary = Color(0xFFFFFFFF),
    secondaryContainer = Color(0xFFCDE7EF),
    onSecondaryContainer = Color(0xFF051F24),
    tertiary = Color(0xFF545E7D),
    onTertiary = Color(0xFFFFFFFF),
    tertiaryContainer = Color(0xFFDAE2FF),
    onTertiaryContainer = Color(0xFF111B35),
    background = Color(0xFFF5FAFC),
    onBackground = Color(0xFF171C1E),
    surface = Color(0xFFF5FAFC),
    onSurface = Color(0xFF171C1E),
    surfaceVariant = Color(0xFFDAE4E8),
    onSurfaceVariant = Color(0xFF3F484B),
    surfaceTint = Color(0xFF00687A),
    inverseSurface = Color(0xFF2C3133),
    inverseOnSurface = Color(0xFFEDF1F3),
    error = Color(0xFFBA1A1A),
    onError = Color(0xFFFFFFFF),
    errorContainer = Color(0xFFFFDAD6),
    onErrorContainer = Color(0xFF410002),
    outline = Color(0xFF6F797C),
    outlineVariant = Color(0xFFBEC8CB),
    scrim = Color(0xFF000000),
    surfaceBright = Color(0xFFF5FAFC),
    surfaceDim = Color(0xFFD5DBDE),
    surfaceContainerLowest = Color(0xFFFFFFFF),
    surfaceContainerLow = Color(0xFFEFF4F7),
    surfaceContainer = Color(0xFFE9EEF1),
    surfaceContainerHigh = Color(0xFFE3E9EC),
    surfaceContainerHighest = Color(0xFFDDE3E6),
)

private val CarpeDarkColors = darkColorScheme(
    primary = Color(0xFF4CD7F0),
    onPrimary = Color(0xFF003640),
    primaryContainer = Color(0xFF004E5C),
    onPrimaryContainer = Color(0xFFA6EFFF),
    inversePrimary = Color(0xFF00687A),
    secondary = Color(0xFFB1CBD3),
    onSecondary = Color(0xFF1C343A),
    secondaryContainer = Color(0xFF334B51),
    onSecondaryContainer = Color(0xFFCDE7EF),
    tertiary = Color(0xFFBCC6EA),
    onTertiary = Color(0xFF26304A),
    tertiaryContainer = Color(0xFF3C4663),
    onTertiaryContainer = Color(0xFFDAE2FF),
    background = Color(0xFF0E1416),
    onBackground = Color(0xFFDDE4E6),
    surface = Color(0xFF0E1416),
    onSurface = Color(0xFFDDE4E6),
    surfaceVariant = Color(0xFF3F484B),
    onSurfaceVariant = Color(0xFFBEC8CB),
    surfaceTint = Color(0xFF4CD7F0),
    inverseSurface = Color(0xFFDDE4E6),
    inverseOnSurface = Color(0xFF2C3133),
    error = Color(0xFFFFB4AB),
    onError = Color(0xFF690005),
    errorContainer = Color(0xFF93000A),
    onErrorContainer = Color(0xFFFFDAD6),
    outline = Color(0xFF899396),
    outlineVariant = Color(0xFF3F484B),
    scrim = Color(0xFF000000),
    surfaceBright = Color(0xFF343A3C),
    surfaceDim = Color(0xFF0E1416),
    surfaceContainerLowest = Color(0xFF090F11),
    surfaceContainerLow = Color(0xFF171C1E),
    surfaceContainer = Color(0xFF1B2123),
    surfaceContainerHigh = Color(0xFF252B2D),
    surfaceContainerHighest = Color(0xFF303638),
)

@OptIn(ExperimentalMaterial3ExpressiveApi::class)
@Composable
fun CarpeCastTheme(
    darkTheme: Boolean = isSystemInDarkTheme(),
    dynamicColor: Boolean = true,
    content: @Composable () -> Unit,
) {
    val colorScheme = when {
        dynamicColor && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S -> {
            val context = LocalContext.current
            if (darkTheme) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)
        }
        darkTheme -> CarpeDarkColors
        else -> CarpeLightColors
    }

    MaterialExpressiveTheme(
        colorScheme = colorScheme,
        motionScheme = MotionScheme.expressive(),
        content = content,
    )
}
