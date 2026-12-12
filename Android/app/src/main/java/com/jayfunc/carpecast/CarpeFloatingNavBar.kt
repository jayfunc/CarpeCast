package com.jayfunc.carpecast

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.animateContentSize
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.animation.core.spring
import androidx.compose.animation.expandHorizontally
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkHorizontally
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3ExpressiveApi
import androidx.compose.material3.FloatingToolbarDefaults
import androidx.compose.material3.HorizontalFloatingToolbar
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationItemIconPosition
import androidx.compose.material3.ShortNavigationBarItem
import androidx.compose.material3.ShortNavigationBarItemDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

internal val NavBarContentHeight = 68.dp
private val NavBarOuterTopPadding = 8.dp
private val NavBarOuterBottomPadding = 24.dp
private val NavBarOuterHorizontalPadding = 16.dp
private val MaxNavigationBarBottomInset = 96.dp

// Space content should leave free so it can rest above the floating pill.
internal val NavBarContentClearance =
    NavBarOuterTopPadding + NavBarContentHeight + NavBarOuterBottomPadding + 16.dp

private data class NavDestination(val labelRes: Int, val iconRes: Int)

private val CarpeNavDestinations = listOf(
    NavDestination(R.string.nav_player, R.drawable.ic_play),
    NavDestination(R.string.nav_devices, R.drawable.ic_devices),
    NavDestination(R.string.nav_settings, R.drawable.ic_settings),
)

internal fun sanitizeNavigationBarBottomInset(systemNavBarInset: Dp): Dp {
    if (!systemNavBarInset.value.isFinite()) return 0.dp
    return systemNavBarInset.coerceIn(0.dp, MaxNavigationBarBottomInset)
}

/**
 * Floating pill navigation: the active destination grows an icon and slides its label in,
 * while inactive destinations show only icons.
 */
@OptIn(ExperimentalMaterial3ExpressiveApi::class)
@Composable
fun CarpeFloatingNavigationBar(
    selectedIndex: Int,
    onSelect: (Int) -> Unit,
    modifier: Modifier = Modifier
) {
    val navBarInset = sanitizeNavigationBarBottomInset(
        WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()
    )
    val haptics = LocalHapticFeedback.current

    Box(
        modifier = modifier
            .fillMaxWidth()
            .padding(
                start = NavBarOuterHorizontalPadding,
                end = NavBarOuterHorizontalPadding,
                top = NavBarOuterTopPadding,
                bottom = NavBarOuterBottomPadding + navBarInset
            ),
        contentAlignment = Alignment.Center
    ) {
        HorizontalFloatingToolbar(
            expanded = true,
            modifier = Modifier
                .animateContentSize()
                .height(NavBarContentHeight),
            shape = RoundedCornerShape(100),
            contentPadding = PaddingValues(horizontal = 4.dp, vertical = 8.dp),
            colors = FloatingToolbarDefaults.standardFloatingToolbarColors(
                toolbarContainerColor = MaterialTheme.colorScheme.primaryContainer
            )
        ) {
            CarpeNavDestinations.forEachIndexed { index, destination ->
                val selected = index == selectedIndex
                ShortNavigationBarItem(
                    selected = selected,
                    onClick = {
                        haptics.performHapticFeedback(HapticFeedbackType.SegmentTick)
                        if (index != selectedIndex) onSelect(index)
                    },
                    icon = {
                        val extraHeight by animateDpAsState(
                            targetValue = if (selected) 16.dp else 0.dp,
                            animationSpec = spring(
                                dampingRatio = Spring.DampingRatioLowBouncy,
                                stiffness = Spring.StiffnessLow
                            ),
                            label = "navIconHeight"
                        )
                        Box(
                            modifier = Modifier.height(26.dp + extraHeight),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                painter = painterResource(destination.iconRes),
                                contentDescription = stringResource(destination.labelRes),
                                modifier = Modifier.size(26.dp)
                            )
                        }
                    },
                    label = {
                        AnimatedVisibility(
                            visible = selected,
                            enter = fadeIn() + slideInHorizontally(
                                initialOffsetX = { -15 },
                                animationSpec = spring(
                                    dampingRatio = Spring.DampingRatioLowBouncy,
                                    stiffness = Spring.StiffnessLow
                                )
                            ) + expandHorizontally(expandFrom = Alignment.Start),
                            exit = fadeOut() + slideOutHorizontally(
                                targetOffsetX = { -15 }
                            ) + shrinkHorizontally(shrinkTowards = Alignment.Start)
                        ) {
                            Text(
                                text = stringResource(destination.labelRes),
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.ExtraBold,
                                maxLines = 1,
                                modifier = Modifier.padding(start = 2.dp, end = 4.dp)
                            )
                        }
                    },
                    iconPosition = NavigationItemIconPosition.Start,
                    colors = ShortNavigationBarItemDefaults.colors(
                        selectedIconColor = MaterialTheme.colorScheme.onPrimary,
                        selectedTextColorStartIconPosition = MaterialTheme.colorScheme.onPrimary,
                        selectedIndicatorColor = MaterialTheme.colorScheme.primary,
                        unselectedIconColor = MaterialTheme.colorScheme.onPrimaryContainer,
                        unselectedTextColor = Color.Transparent
                    ),
                    modifier = Modifier
                        .padding(horizontal = 4.dp)
                        .fillMaxHeight()
                )
            }
        }
    }
}
