using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace CoordinateDescentWinFormsMono
{
    public sealed class CoordinateDescentPlot : Control
    {
        private Func<double, double, double> function;
        // Search bounds are the actual optimization constraints entered by the user.
        private double xMin = -5, xMax = 5, yMin = -5, yMax = 5;
        // View bounds may be wider so closed level curves are not cut by the chart border.
        private double viewXMin = -5, viewXMax = 5, viewYMin = -5, viewYMax = 5;
        private double[] contourLevels = new double[0];
        private IList<CoordinatePoint> path = new List<CoordinatePoint>();
        private double resultX, resultY, resultValue;
        private bool hasResult;

        private static readonly double[] Quantiles = { 0.06, 0.12, 0.20, 0.30, 0.43, 0.58, 0.74, 0.88 };

        public CoordinateDescentPlot()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            ForeColor = Color.FromArgb(35, 40, 45);
            Font = new Font("Segoe UI", 8.5F);
            MinimumSize = new Size(420, 260);
        }

        public void SetView(Func<double, double, double> objective, double minX, double maxX,
            double minY, double maxY, IList<CoordinatePoint> points,
            bool showResult, double x, double y, double value)
        {
            function = objective;
            xMin = minX; xMax = maxX; yMin = minY; yMax = maxY;
            path = points ?? new List<CoordinatePoint>();
            hasResult = showResult;
            resultX = x; resultY = y; resultValue = value;
            PrepareViewBounds();
            Invalidate();
        }

        private void PrepareViewBounds()
        {
            viewXMin = xMin; viewXMax = xMax;
            viewYMin = yMin; viewYMax = yMax;
            contourLevels = GetContourLevels();
            if (function == null || contourLevels.Length == 0) return;

            double[] originalLevels = contourLevels;
            double[] candidateLevels = originalLevels;
            bool fittedClosedContours = false;

            // Refit using only levels that form closed curves. This prevents a function with
            // open/unbounded level lines (for example, f(x,y)=x+y) from expanding the chart
            // indefinitely just because those lines always intersect its border.
            for (int filterPass = 0; filterPass < 5; filterPass++)
            {
                viewXMin = xMin; viewXMax = xMax;
                viewYMin = yMin; viewYMax = yMax;
                contourLevels = candidateLevels;
                ExpandViewForCurrentLevels();

                List<double> closedLevels = new List<double>();
                for (int i = 0; i < candidateLevels.Length; i++)
                {
                    double level = candidateLevels[i];
                    bool crosses = EdgeCrossesLevel(true, viewXMin, viewYMin, viewYMax, level) ||
                                   EdgeCrossesLevel(true, viewXMax, viewYMin, viewYMax, level) ||
                                   EdgeCrossesLevel(false, viewYMin, viewXMin, viewXMax, level) ||
                                   EdgeCrossesLevel(false, viewYMax, viewXMin, viewXMax, level);
                    if (!crosses) closedLevels.Add(level);
                }

                if (closedLevels.Count == 0)
                {
                    // No closed contours were found: keep the original view and show open
                    // contour lines clipped naturally by the plot rectangle.
                    viewXMin = xMin; viewXMax = xMax;
                    viewYMin = yMin; viewYMax = yMax;
                    contourLevels = originalLevels;
                    break;
                }

                if (closedLevels.Count == candidateLevels.Length)
                {
                    contourLevels = closedLevels.ToArray();
                    fittedClosedContours = true;
                    break;
                }

                // Some outer levels were open at the current display limit. Exclude them,
                // then restart from the search rectangle to fit the remaining closed levels.
                candidateLevels = closedLevels.ToArray();
                if (filterPass == 4)
                {
                    contourLevels = candidateLevels;
                    fittedClosedContours = true;
                }
            }

            if (fittedClosedContours)
            {
                // A small margin keeps the outermost complete contour away from the border.
                double padX = (viewXMax - viewXMin) * 0.055;
                double padY = (viewYMax - viewYMin) * 0.055;
                viewXMin -= padX; viewXMax += padX;
                viewYMin -= padY; viewYMax += padY;
            }
        }

        private void ExpandViewForCurrentLevels()
        {
            // Expand only those sides that cut one of the selected level curves.
            // A bounded number of passes prevents unbounded growth for open/unbounded contours.
            for (int pass = 0; pass < 5; pass++)
            {
                bool expandLeft = EdgeCrossesLevels(true, viewXMin, viewYMin, viewYMax);
                bool expandRight = EdgeCrossesLevels(true, viewXMax, viewYMin, viewYMax);
                bool expandBottom = EdgeCrossesLevels(false, viewYMin, viewXMin, viewXMax);
                bool expandTop = EdgeCrossesLevels(false, viewYMax, viewXMin, viewXMax);

                if (!expandLeft && !expandRight && !expandBottom && !expandTop) return;

                double spanX = viewXMax - viewXMin;
                double spanY = viewYMax - viewYMin;
                double growX = Math.Max(spanX * 0.5, Math.Max(1e-9, Math.Abs(xMax - xMin) * 0.05));
                double growY = Math.Max(spanY * 0.5, Math.Max(1e-9, Math.Abs(yMax - yMin) * 0.05));
                if (expandLeft) viewXMin -= growX;
                if (expandRight) viewXMax += growX;
                if (expandBottom) viewYMin -= growY;
                if (expandTop) viewYMax += growY;

                // Guard against pathological functions whose level sets are open or unbounded.
                double maxSpanX = Math.Abs(xMax - xMin) * 32.0;
                double maxSpanY = Math.Abs(yMax - yMin) * 32.0;
                if (viewXMax - viewXMin > maxSpanX || viewYMax - viewYMin > maxSpanY) return;
            }
        }

        private double[] GetContourLevels()
        {
            if (function == null) return new double[0];
            const int samples = 64;
            List<double> values = new List<double>((samples + 1) * (samples + 1));
            for (int i = 0; i <= samples; i++)
            {
                double x = xMin + (xMax - xMin) * i / samples;
                for (int j = 0; j <= samples; j++)
                {
                    double y = yMin + (yMax - yMin) * j / samples;
                    double value;
                    if (TryEvaluate(x, y, out value)) values.Add(value);
                }
            }
            if (values.Count < 20) return new double[0];
            values.Sort();
            double min = values[0], max = values[values.Count - 1];
            if (Math.Abs(max - min) <= 1e-14 * (1.0 + Math.Abs(max))) return new double[0];

            List<double> levels = new List<double>();
            for (int i = 0; i < Quantiles.Length; i++)
            {
                int index = Math.Min(values.Count - 1, (int)(Quantiles[i] * (values.Count - 1)));
                double level = values[index];
                if (levels.Count == 0 || Math.Abs(level - levels[levels.Count - 1]) > 1e-12 * (1.0 + Math.Abs(level)))
                    levels.Add(level);
            }
            return levels.ToArray();
        }

        // vertical=true: x is fixed and y varies; otherwise y is fixed and x varies.
        private bool EdgeCrossesLevels(bool vertical, double fixedCoordinate, double varyingMin, double varyingMax)
        {
            for (int i = 0; i < contourLevels.Length; i++)
                if (EdgeCrossesLevel(vertical, fixedCoordinate, varyingMin, varyingMax, contourLevels[i])) return true;
            return false;
        }

        private bool EdgeCrossesLevel(bool vertical, double fixedCoordinate, double varyingMin,
            double varyingMax, double level)
        {
            const int samples = 96;
            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            int finiteCount = 0;
            for (int i = 0; i <= samples; i++)
            {
                double varying = varyingMin + (varyingMax - varyingMin) * i / samples;
                double value;
                bool ok = vertical
                    ? TryEvaluate(fixedCoordinate, varying, out value)
                    : TryEvaluate(varying, fixedCoordinate, out value);
                if (!ok) continue;
                if (value < min) min = value;
                if (value > max) max = value;
                finiteCount++;
            }
            if (finiteCount < 8) return false;
            double tolerance = 1e-10 * (1.0 + Math.Abs(level));
            return level >= min - tolerance && level <= max + tolerance;
        }

        private bool TryEvaluate(double x, double y, out double value)
        {
            try
            {
                value = function(x, y);
                return CoordinateDescentSolver.IsFinite(value);
            }
            catch
            {
                value = double.NaN;
                return false;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);

            Rectangle plot = new Rectangle(66, 34, Math.Max(20, Width - 94), Math.Max(20, Height - 88));
            using (Pen border = new Pen(Color.FromArgb(175, 181, 186)))
                g.DrawRectangle(border, plot);

            if (function == null)
            {
                DrawCentered(g, "Задайте функцию и выполните расчёт, чтобы увидеть линии уровня и траекторию.", plot, Muted());
                DrawLegend(g);
                return;
            }

            DrawGridAndAxes(g, plot);
            DrawContours(g, plot);
            DrawSearchBounds(g, plot);
            DrawPath(g, plot);
            DrawHeader(g);
            DrawLegend(g);
        }

        private void DrawGridAndAxes(Graphics g, Rectangle plot)
        {
            using (Pen grid = new Pen(Color.FromArgb(232, 234, 236)))
            using (Pen zero = new Pen(Color.FromArgb(160, 166, 172), 1.4F))
            using (Brush text = new SolidBrush(Color.FromArgb(85, 91, 97)))
            {
                for (int i = 0; i <= 5; i++)
                {
                    float px = plot.Left + plot.Width * i / 5F;
                    float py = plot.Top + plot.Height * i / 5F;
                    g.DrawLine(grid, px, plot.Top, px, plot.Bottom);
                    g.DrawLine(grid, plot.Left, py, plot.Right, py);
                    string sx = Format(viewXMin + (viewXMax - viewXMin) * i / 5.0);
                    string sy = Format(viewYMax - (viewYMax - viewYMin) * i / 5.0);
                    SizeF sxSize = g.MeasureString(sx, Font);
                    g.DrawString(sx, Font, text, px - sxSize.Width / 2F, plot.Bottom + 4);
                    SizeF sySize = g.MeasureString(sy, Font);
                    g.DrawString(sy, Font, text, Math.Max(1, plot.Left - sySize.Width - 8), py - sySize.Height / 2F);
                }

                if (viewXMin <= 0 && viewXMax >= 0)
                {
                    float px = MapX(0, plot);
                    g.DrawLine(zero, px, plot.Top, px, plot.Bottom);
                }
                if (viewYMin <= 0 && viewYMax >= 0)
                {
                    float py = MapY(0, plot);
                    g.DrawLine(zero, plot.Left, py, plot.Right, py);
                }
                g.DrawString("x", Font, text, plot.Right - 8, plot.Bottom + 20);
                g.DrawString("y", Font, text, 12, plot.Top - 3);
            }
        }

        private void DrawContours(Graphics g, Rectangle plot)
        {
            if (contourLevels == null || contourLevels.Length == 0)
            {
                DrawCentered(g, "На выбранной области не удалось построить конечные линии уровня.", plot, Muted());
                return;
            }

            const int count = 112;
            double[,] values = new double[count + 1, count + 1];
            for (int i = 0; i <= count; i++)
            {
                double x = viewXMin + (viewXMax - viewXMin) * i / count;
                for (int j = 0; j <= count; j++)
                {
                    double y = viewYMax - (viewYMax - viewYMin) * j / count;
                    double value;
                    values[i, j] = TryEvaluate(x, y, out value) ? value : double.NaN;
                }
            }

            GraphicsState state = g.Save();
            g.SetClip(plot);
            using (Pen contour = new Pen(Color.FromArgb(112, 137, 153), 1.0F))
            {
                for (int q = 0; q < contourLevels.Length; q++)
                {
                    double level = contourLevels[q];
                    contour.DashStyle = q % 2 == 1 ? DashStyle.Dot : DashStyle.Solid;
                    for (int i = 0; i < count; i++)
                    {
                        for (int j = 0; j < count; j++)
                        {
                            double v0 = values[i, j];
                            double v1 = values[i + 1, j];
                            double v2 = values[i + 1, j + 1];
                            double v3 = values[i, j + 1];
                            if (double.IsNaN(v0) || double.IsNaN(v1) || double.IsNaN(v2) || double.IsNaN(v3)) continue;
                            List<PointF> crossings = new List<PointF>(4);
                            AddCrossing(crossings, i, j, v0, i + 1, j, v1, level, plot, count);
                            AddCrossing(crossings, i + 1, j, v1, i + 1, j + 1, v2, level, plot, count);
                            AddCrossing(crossings, i + 1, j + 1, v2, i, j + 1, v3, level, plot, count);
                            AddCrossing(crossings, i, j + 1, v3, i, j, v0, level, plot, count);
                            if (crossings.Count == 2) g.DrawLine(contour, crossings[0], crossings[1]);
                            else if (crossings.Count == 4)
                            {
                                g.DrawLine(contour, crossings[0], crossings[1]);
                                g.DrawLine(contour, crossings[2], crossings[3]);
                            }
                        }
                    }
                }
            }
            g.Restore(state);
        }

        private void DrawSearchBounds(Graphics g, Rectangle plot)
        {
            PointF topLeft = Map(xMin, yMax, plot);
            PointF bottomRight = Map(xMax, yMin, plot);
            RectangleF bounds = RectangleF.FromLTRB(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
            GraphicsState state = g.Save();
            g.SetClip(plot);
            using (Pen search = new Pen(Color.FromArgb(145, 105, 111, 117), 1.2F))
            {
                search.DashStyle = DashStyle.Dash;
                g.DrawRectangle(search, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
            g.Restore(state);
        }

        private void AddCrossing(List<PointF> output, int x1, int y1, double v1,
            int x2, int y2, double v2, double level, Rectangle plot, int count)
        {
            bool a = v1 < level;
            bool b = v2 < level;
            if (a == b) return;
            double denominator = v2 - v1;
            if (Math.Abs(denominator) < 1e-300) return;
            double t = (level - v1) / denominator;
            double gx = x1 + (x2 - x1) * t;
            double gy = y1 + (y2 - y1) * t;
            double x = viewXMin + (viewXMax - viewXMin) * gx / count;
            double y = viewYMax - (viewYMax - viewYMin) * gy / count;
            output.Add(Map(x, y, plot));
        }

        private void DrawPath(Graphics g, Rectangle plot)
        {
            if (path == null || path.Count == 0) return;
            GraphicsState state = g.Save();
            g.SetClip(plot);
            using (Pen pathPen = new Pen(Color.FromArgb(44, 112, 178), 2.2F))
            using (Brush startBrush = new SolidBrush(Color.FromArgb(36, 143, 86)))
            using (Brush finishBrush = new SolidBrush(Color.FromArgb(205, 83, 67)))
            using (Pen pointBorder = new Pen(Color.White, 1.2F))
            {
                if (path.Count > 1)
                {
                    int stride = Math.Max(1, path.Count / 5000);
                    int previousIndex = 0;
                    for (int i = stride; i < path.Count; i += stride)
                    {
                        PointF p1 = Map(path[previousIndex].X, path[previousIndex].Y, plot);
                        PointF p2 = Map(path[i].X, path[i].Y, plot);
                        g.DrawLine(pathPen, p1, p2);
                        previousIndex = i;
                    }
                    if (previousIndex != path.Count - 1)
                    {
                        PointF p1 = Map(path[previousIndex].X, path[previousIndex].Y, plot);
                        PointF p2 = Map(path[path.Count - 1].X, path[path.Count - 1].Y, plot);
                        g.DrawLine(pathPen, p1, p2);
                    }
                }
                PointF first = Map(path[0].X, path[0].Y, plot);
                g.FillEllipse(startBrush, first.X - 5, first.Y - 5, 10, 10);
                if (hasResult)
                {
                    PointF last = Map(resultX, resultY, plot);
                    g.FillEllipse(finishBrush, last.X - 6, last.Y - 6, 12, 12);
                    g.DrawEllipse(pointBorder, last.X - 6, last.Y - 6, 12, 12);
                }
            }
            g.Restore(state);
        }

        private void DrawHeader(Graphics g)
        {
            string text = hasResult
                ? "Линии уровня f(x,y) и траектория спуска   |   X = " + Format(resultX) +
                  "   Y = " + Format(resultY) + "   f = " + Format(resultValue)
                : "Линии уровня целевой функции f(x,y)";
            using (Brush brush = new SolidBrush(Color.FromArgb(43, 49, 55)))
                g.DrawString(text, new Font(Font, FontStyle.Bold), brush, 72, 8);
        }

        private void DrawLegend(Graphics g)
        {
            int y = Height - 23;
            using (Pen contour = new Pen(Color.FromArgb(112, 137, 153), 1.4F))
            using (Pen pathPen = new Pen(Color.FromArgb(44, 112, 178), 2.2F))
            using (Pen searchPen = new Pen(Color.FromArgb(145, 105, 111, 117), 1.2F))
            using (Brush start = new SolidBrush(Color.FromArgb(36, 143, 86)))
            using (Brush finish = new SolidBrush(Color.FromArgb(205, 83, 67)))
            using (Brush text = new SolidBrush(Color.FromArgb(85, 91, 97)))
            {
                searchPen.DashStyle = DashStyle.Dash;
                g.DrawLine(contour, 76, y + 6, 98, y + 6);
                g.DrawString("линии уровня", Font, text, 104, y - 2);
                g.DrawLine(pathPen, 210, y + 6, 232, y + 6);
                g.DrawString("траектория", Font, text, 238, y - 2);
                g.DrawRectangle(searchPen, 338, y + 1, 18, 10);
                g.DrawString("область поиска", Font, text, 362, y - 2);
                g.FillEllipse(start, 470, y + 1, 10, 10);
                g.DrawString("старт", Font, text, 485, y - 2);
                g.FillEllipse(finish, 535, y + 1, 10, 10);
                g.DrawString("результат", Font, text, 550, y - 2);
            }
        }

        private PointF Map(double x, double y, Rectangle plot)
        {
            return new PointF(MapX(x, plot), MapY(y, plot));
        }
        private float MapX(double x, Rectangle plot)
        {
            return plot.Left + (float)((x - viewXMin) / (viewXMax - viewXMin) * plot.Width);
        }
        private float MapY(double y, Rectangle plot)
        {
            return plot.Top + (float)((viewYMax - y) / (viewYMax - viewYMin) * plot.Height);
        }
        private static string Format(double value)
        {
            return value.ToString("0.####", CultureInfo.InvariantCulture);
        }
        private static Color Muted() { return Color.FromArgb(105, 111, 117); }
        private void DrawCentered(Graphics g, string message, Rectangle bounds, Color color)
        {
            using (Brush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(message, Font, brush, bounds, format);
        }
    }
}
