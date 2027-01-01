using System;
using System.Windows;
using System.Windows.Controls;

namespace OneStepLess
{
    /// <summary>
    /// A wrapping card grid that divides the available width into equal columns,
    /// so the last column always reaches the right edge instead of leaving a gap.
    /// </summary>
    public sealed class CardGridPanel : Panel
    {
        public static readonly DependencyProperty MinItemWidthProperty =
            DependencyProperty.Register(nameof(MinItemWidth), typeof(double), typeof(CardGridPanel),
                new FrameworkPropertyMetadata(204.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty ItemHeightProperty =
            DependencyProperty.Register(nameof(ItemHeight), typeof(double), typeof(CardGridPanel),
                new FrameworkPropertyMetadata(158.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty GapProperty =
            DependencyProperty.Register(nameof(Gap), typeof(double), typeof(CardGridPanel),
                new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty MinColumnsProperty =
            DependencyProperty.Register(nameof(MinColumns), typeof(int), typeof(CardGridPanel),
                new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinItemWidth
        {
            get => (double)GetValue(MinItemWidthProperty);
            set => SetValue(MinItemWidthProperty, value);
        }

        public double ItemHeight
        {
            get => (double)GetValue(ItemHeightProperty);
            set => SetValue(ItemHeightProperty, value);
        }

        public double Gap
        {
            get => (double)GetValue(GapProperty);
            set => SetValue(GapProperty, value);
        }

        /// <summary>列数下限：窗口再窄也不低于这个列数（列表模式用 2 保证始终至少两列）。</summary>
        public int MinColumns
        {
            get => (int)GetValue(MinColumnsProperty);
            set => SetValue(MinColumnsProperty, value);
        }

        private int GetColumnCount(double width)
        {
            var minColumns = Math.Max(1, MinColumns);
            if (double.IsInfinity(width) || double.IsNaN(width) || width <= 0)
            {
                return minColumns;
            }

            var count = (int)Math.Floor((width + Gap) / (Math.Max(1, MinItemWidth) + Gap));
            return Math.Max(minColumns, count);
        }

        private double GetItemWidth(double width, int columns)
        {
            return Math.Max(1, (width - Gap * (columns - 1)) / columns);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var count = InternalChildren.Count;
            if (count == 0)
            {
                return new Size(0, 0);
            }

            var width = double.IsInfinity(availableSize.Width) || availableSize.Width <= 0
                ? MinItemWidth
                : availableSize.Width;
            var columns = GetColumnCount(width);
            var itemWidth = GetItemWidth(width, columns);
            var itemHeight = Math.Max(1, ItemHeight);

            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(itemWidth, itemHeight));
            }

            var rows = (int)Math.Ceiling(count / (double)columns);
            var height = rows * itemHeight + Math.Max(0, rows - 1) * Gap;
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var count = InternalChildren.Count;
            if (count == 0)
            {
                return finalSize;
            }

            var width = double.IsInfinity(finalSize.Width) || finalSize.Width <= 0
                ? MinItemWidth
                : finalSize.Width;
            var columns = GetColumnCount(width);
            var itemWidth = GetItemWidth(width, columns);
            var itemHeight = Math.Max(1, ItemHeight);

            for (var i = 0; i < count; i++)
            {
                var row = i / columns;
                var column = i % columns;
                var child = InternalChildren[i];
                child.Arrange(new Rect(
                    column * (itemWidth + Gap),
                    row * (itemHeight + Gap),
                    itemWidth,
                    itemHeight));
            }

            var rows = (int)Math.Ceiling(count / (double)columns);
            return new Size(width, rows * itemHeight + Math.Max(0, rows - 1) * Gap);
        }
    }
}
