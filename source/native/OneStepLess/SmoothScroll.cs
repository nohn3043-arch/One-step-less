using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OneStepLess;

/// <summary>
/// 让 ScrollViewer 的滚轮滚动变慢、变顺：每个滚轮刻度只滚一小段，
/// 再用短促的缓出动画把位移补完（类似豆包 / ChatGPT 的滚动手感）。
/// </summary>
public static class SmoothScroll
{
    /// <summary>每个标准滚轮刻度滚动的距离（DIP）。</summary>
    public const double WheelStep = 32;

    /// <summary>每帧向目标位置逼近的比例，越小越慢、越绵。</summary>
    public const double EaseFactor = 0.09;

    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(15);

    private sealed class State
    {
        public required ScrollViewer Viewer { get; init; }
        public DispatcherTimer? Timer { get; set; }
        public double Target { get; set; }
    }

    private static readonly Dictionary<ScrollViewer, State> States = new();

    public static void Enable(ScrollViewer viewer)
    {
        if (States.ContainsKey(viewer)) return;

        var state = new State { Viewer = viewer, Target = viewer.VerticalOffset };
        States[viewer] = state;

        viewer.PreviewMouseWheel += (_, e) => OnWheel(state, e);
        viewer.ScrollChanged += (_, _) =>
        {
            // 用户拖动 / 程序直接滚动时，动画结束后把目标对齐到真实位置
            if (state.Timer == null) state.Target = viewer.VerticalOffset;
        };
    }

    private static void OnWheel(State state, MouseWheelEventArgs e)
    {
        var viewer = state.Viewer;
        if (viewer.ScrollableHeight <= 0) return;

        e.Handled = true;
        if (state.Timer == null) state.Target = viewer.VerticalOffset;

        var notches = e.Delta / 120.0;
        state.Target = Math.Clamp(state.Target - notches * WheelStep, 0, viewer.ScrollableHeight);

        if (state.Timer != null) return;
        state.Timer = new DispatcherTimer { Interval = FrameInterval };
        state.Timer.Tick += (_, _) => Tick(state);
        state.Timer.Start();
    }

    private static void Tick(State state)
    {
        var viewer = state.Viewer;
        state.Target = Math.Clamp(state.Target, 0, viewer.ScrollableHeight);

        var current = viewer.VerticalOffset;
        var remaining = state.Target - current;
        if (Math.Abs(remaining) < 0.5 || viewer.ScrollableHeight <= 0)
        {
            viewer.ScrollToVerticalOffset(state.Target);
            state.Timer?.Stop();
            state.Timer = null;
            return;
        }

        viewer.ScrollToVerticalOffset(current + remaining * EaseFactor);
    }
}