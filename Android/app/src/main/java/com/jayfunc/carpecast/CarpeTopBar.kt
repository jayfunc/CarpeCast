package com.jayfunc.carpecast

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.lerp
import androidx.compose.ui.zIndex

internal val TopBarExpandedHeight = 88.dp
internal val TopBarCollapsedHeight = 56.dp
internal val TopBarCollapseDistance = TopBarExpandedHeight - TopBarCollapsedHeight

@Composable
fun CollapsibleTopBar(
    title: String,
    collapseFraction: Float,
    modifier: Modifier = Modifier,
    actions: @Composable RowScope.() -> Unit = {},
    titleStyle: TextStyle = MaterialTheme.typography.headlineMedium
) {
    val fraction = collapseFraction.coerceIn(0f, 1f)
    val statusBarHeight = WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
    val barHeight = lerp(TopBarExpandedHeight, TopBarCollapsedHeight, fraction) + statusBarHeight
    val backgroundAlpha = (fraction * 2f).coerceIn(0f, 1f)
    val titleScale = 1.2f + (0.8f - 1.2f) * fraction
    val titleSize = titleStyle.fontSize * titleScale

    Box(
        modifier = modifier
            .fillMaxWidth()
            .height(barHeight)
            .background(
                MaterialTheme.colorScheme.surfaceContainerHigh.copy(alpha = backgroundAlpha)
            )
            .zIndex(5f)
    ) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .statusBarsPadding()
        ) {
            Row(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(start = 20.dp, end = 12.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = title,
                    style = titleStyle.copy(
                        fontSize = titleSize,
                        lineHeight = titleSize * 1.1f,
                        fontWeight = FontWeight.Bold
                    ),
                    color = MaterialTheme.colorScheme.onSurface,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f)
                )
                Spacer(modifier = Modifier.width(12.dp))
                actions()
            }
        }
    }
}
