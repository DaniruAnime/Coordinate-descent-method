using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace CoordinateDescentWinFormsMono
{
    public sealed class OptimizationProblem
    {
        public Func<double, double, double> Function { get; set; }
        public double X0 { get; set; }
        public double Y0 { get; set; }
        public double XMin { get; set; }
        public double XMax { get; set; }
        public double YMin { get; set; }
        public double YMax { get; set; }
        public double Epsilon { get; set; }
        public int MaxIterations { get; set; }
    }

    public sealed class IterationRecord
    {
        public int Iteration { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Value { get; set; }
        public double DeltaX { get; set; }
        public double DeltaY { get; set; }
        public double DeltaValue { get; set; }
    }

    public sealed class CoordinatePoint
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    public sealed class OptimizationResult
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Value { get; set; }
        public bool Converged { get; set; }
        public string Message { get; set; }
        public double ElapsedMilliseconds { get; set; }
        public List<IterationRecord> History { get; private set; }
        public List<CoordinatePoint> Path { get; private set; }
        public bool PotentialMultimodality { get; set; }
        public bool FlatXDirection { get; set; }
        public bool FlatYDirection { get; set; }

        public OptimizationResult()
        {
            History = new List<IterationRecord>();
            Path = new List<CoordinatePoint>();
        }
    }

    /// <summary>
    /// Cyclic coordinate descent with bounded one-dimensional golden-section minimization.
    /// Golden-section search assumes each coordinate section is unimodal on its interval.
    /// </summary>
    public static class CoordinateDescentSolver
    {
        private const int MaxLineSearchIterations = 256;

        public static void Validate(OptimizationProblem problem)
        {
            if (problem == null) throw new ArgumentNullException("problem");
            if (problem.Function == null) throw new ArgumentException("Не задана целевая функция.");
            EnsureFinite(problem.X0, "Начальное x");
            EnsureFinite(problem.Y0, "Начальное y");
            EnsureFinite(problem.XMin, "X min");
            EnsureFinite(problem.XMax, "X max");
            EnsureFinite(problem.YMin, "Y min");
            EnsureFinite(problem.YMax, "Y max");
            EnsureFinite(problem.Epsilon, "Точность");
            if (problem.XMin >= problem.XMax) throw new ArgumentException("Для X должно выполняться X min < X max.");
            if (problem.YMin >= problem.YMax) throw new ArgumentException("Для Y должно выполняться Y min < Y max.");
            if (problem.X0 < problem.XMin || problem.X0 > problem.XMax)
                throw new ArgumentException("Начальное x должно находиться внутри заданного диапазона X.");
            if (problem.Y0 < problem.YMin || problem.Y0 > problem.YMax)
                throw new ArgumentException("Начальное y должно находиться внутри заданного диапазона Y.");
            if (problem.Epsilon <= 0.0)
                throw new ArgumentException("Точность ε должна быть положительным числом.");
            if (problem.MaxIterations < 1 || problem.MaxIterations > 20000)
                throw new ArgumentException("Количество итераций должно быть от 1 до 20000.");
            if (Math.Abs(problem.XMin) > 1e12 || Math.Abs(problem.XMax) > 1e12 ||
                Math.Abs(problem.YMin) > 1e12 || Math.Abs(problem.YMax) > 1e12)
                throw new ArgumentException("Границы поиска по модулю не должны превышать 1e12.");
        }

        public static OptimizationResult Solve(OptimizationProblem problem, CancellationToken cancellationToken)
        {
            Validate(problem);
            Stopwatch stopwatch = Stopwatch.StartNew();
            OptimizationResult result = new OptimizationResult();

            double x = problem.X0;
            double y = problem.Y0;
            double value = Evaluate(problem.Function, x, y);
            if (!IsFinite(value))
                throw new ArithmeticException("Целевая функция не определена в начальной точке. Проверьте область определения.");

            result.Path.Add(new CoordinatePoint { X = x, Y = y });
            result.History.Add(new IterationRecord
            {
                Iteration = 0, X = x, Y = y, Value = value,
                DeltaX = 0.0, DeltaY = 0.0, DeltaValue = 0.0
            });

            bool converged = false;
            double lineTolerance = Math.Max(problem.Epsilon * 0.1, 1e-12);

            for (int iteration = 1; iteration <= problem.MaxIterations; iteration++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double oldX = x;
                double oldY = y;
                double oldValue = value;

                SearchResult xSearch = GoldenSection(
                    delegate(double candidate) { return Evaluate(problem.Function, candidate, y); },
                    problem.XMin, problem.XMax, x, lineTolerance, cancellationToken);
                x = xSearch.Point;
                result.PotentialMultimodality = result.PotentialMultimodality || xSearch.PotentialMultimodality;
                result.FlatXDirection = result.FlatXDirection || xSearch.IsFlat;
                result.Path.Add(new CoordinatePoint { X = x, Y = y });

                SearchResult ySearch = GoldenSection(
                    delegate(double candidate) { return Evaluate(problem.Function, x, candidate); },
                    problem.YMin, problem.YMax, y, lineTolerance, cancellationToken);
                y = ySearch.Point;
                result.PotentialMultimodality = result.PotentialMultimodality || ySearch.PotentialMultimodality;
                result.FlatYDirection = result.FlatYDirection || ySearch.IsFlat;
                result.Path.Add(new CoordinatePoint { X = x, Y = y });

                value = Evaluate(problem.Function, x, y);
                if (!IsFinite(value))
                    throw new ArithmeticException("Целевая функция вернула NaN или Infinity во время поиска. Проверьте формулу и область поиска.");

                double dx = Math.Abs(x - oldX);
                double dy = Math.Abs(y - oldY);
                double df = Math.Abs(value - oldValue);
                result.History.Add(new IterationRecord
                {
                    Iteration = iteration,
                    X = x,
                    Y = y,
                    Value = value,
                    DeltaX = dx,
                    DeltaY = dy,
                    DeltaValue = df
                });

                double stepNorm = Math.Sqrt(dx * dx + dy * dy);
                double pointScale = 1.0 + Math.Sqrt(x * x + y * y);
                double valueScale = 1.0 + Math.Abs(value);
                if (stepNorm <= problem.Epsilon * pointScale && df <= problem.Epsilon * valueScale)
                {
                    converged = true;
                    break;
                }

                // Coordinate minimization should not increase f. A tiny increase can be rounding noise.
                double monotonicTolerance = 1e-10 * (1.0 + Math.Abs(oldValue));
                if (value > oldValue + monotonicTolerance)
                    result.Message = "Предупреждение: значение функции увеличилось. Возможна немонотонность координатного сечения или численная нестабильность.";
            }

            stopwatch.Stop();
            result.X = x;
            result.Y = y;
            result.Value = value;
            result.Converged = converged;
            result.ElapsedMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
            if (String.IsNullOrEmpty(result.Message))
            {
                result.Message = converged
                    ? "Критерий остановки выполнен. Найден координатный минимум в заданной области."
                    : "Достигнут предел итераций. Требуемая точность не подтверждена.";
            }
            if (result.PotentialMultimodality)
                result.Message += " Предупреждение: на одном из координатных сечений обнаружены признаки нескольких минимумов; поиск золотого сечения может выбрать не глобальный минимум.";
            if (result.FlatXDirection || result.FlatYDirection)
            {
                string directions = result.FlatXDirection && result.FlatYDirection
                    ? "по X и Y"
                    : (result.FlatXDirection ? "по X" : "по Y");
                result.Message += " На одном из проходов функция оказалась практически постоянной " + directions + "; соответствующая координата сохранена без произвольного смещения.";
            }
            return result;
        }

        private static SearchResult GoldenSection(Func<double, double> function, double left, double right,
            double preferredPoint, double tolerance, CancellationToken token)
        {
            // If the objective is numerically constant along this coordinate section,
            // every point is an equally good minimizer. Preserve the current coordinate
            // instead of letting golden-section tie-breaking drift toward a bound.
            double flatValue;
            if (TryDetectFlatSection(function, left, right, preferredPoint, token, out flatValue))
            {
                return new SearchResult
                {
                    Point = preferredPoint,
                    Value = flatValue,
                    PotentialMultimodality = false,
                    IsFlat = true
                };
            }

            const double ratio = 0.6180339887498948482;
            double a = left;
            double b = right;
            double c = b - ratio * (b - a);
            double d = a + ratio * (b - a);
            double fc = SafeEvaluate(function, c);
            double fd = SafeEvaluate(function, d);
            int iterations = 0;

            while (Math.Abs(b - a) > tolerance * (1.0 + Math.Max(Math.Abs(a), Math.Abs(b))) &&
                   iterations < MaxLineSearchIterations)
            {
                if ((iterations & 15) == 0) token.ThrowIfCancellationRequested();
                if (fc <= fd)
                {
                    b = d;
                    d = c;
                    fd = fc;
                    c = b - ratio * (b - a);
                    fc = SafeEvaluate(function, c);
                }
                else
                {
                    a = c;
                    c = d;
                    fc = fd;
                    d = a + ratio * (b - a);
                    fd = SafeEvaluate(function, d);
                }
                iterations++;
            }

            double mid = (a + b) * 0.5;
            double bestPoint = mid;
            double bestValue = SafeEvaluate(function, mid);
            Consider(function, left, ref bestPoint, ref bestValue);
            Consider(function, right, ref bestPoint, ref bestValue);
            Consider(function, c, ref bestPoint, ref bestValue);
            Consider(function, d, ref bestPoint, ref bestValue);

            if (double.IsPositiveInfinity(bestValue))
                throw new ArithmeticException("Не удалось найти конечное значение функции на одном из координатных отрезков.");

            // A coarse scan is a diagnostic only: it can reveal a lower basin missed by
            // golden-section search, but cannot prove unimodality or global optimality.
            int localMinimumCount = 0;
            const int scanSegments = 32;
            double previous = SafeEvaluate(function, left);
            double current = SafeEvaluate(function, left + (right - left) / scanSegments);
            for (int i = 1; i < scanSegments; i++)
            {
                double next = SafeEvaluate(function, left + (right - left) * (i + 1) / scanSegments);
                if (current <= previous && current <= next &&
                    (current < previous || current < next))
                    localMinimumCount++;
                previous = current;
                current = next;
            }
            bool possibleMultiple = localMinimumCount > 1;
            double scanBest = double.PositiveInfinity;
            for (int i = 0; i <= scanSegments; i++)
            {
                double sample = SafeEvaluate(function, left + (right - left) * i / scanSegments);
                if (sample < scanBest) scanBest = sample;
            }
            double diagnosticTolerance = 1e-8 * (1.0 + Math.Abs(bestValue));
            if (scanBest < bestValue - diagnosticTolerance) possibleMultiple = true;

            return new SearchResult { Point = bestPoint, Value = bestValue, PotentialMultimodality = possibleMultiple, IsFlat = false };
        }

        private static bool TryDetectFlatSection(Func<double, double> function, double left, double right,
            double preferredPoint, CancellationToken token, out double valueAtPreferredPoint)
        {
            const int sampleSegments = 32;
            const double machineEpsilon = 2.2204460492503131e-16;
            double minimum = double.PositiveInfinity;
            double maximum = double.NegativeInfinity;

            for (int i = 0; i <= sampleSegments; i++)
            {
                if ((i & 7) == 0) token.ThrowIfCancellationRequested();
                double coordinate = left + (right - left) * i / sampleSegments;
                double sample = SafeEvaluate(function, coordinate);
                if (!IsFinite(sample))
                {
                    valueAtPreferredPoint = double.NaN;
                    return false;
                }
                if (sample < minimum) minimum = sample;
                if (sample > maximum) maximum = sample;
            }

            valueAtPreferredPoint = SafeEvaluate(function, preferredPoint);
            if (!IsFinite(valueAtPreferredPoint)) return false;
            if (valueAtPreferredPoint < minimum) minimum = valueAtPreferredPoint;
            if (valueAtPreferredPoint > maximum) maximum = valueAtPreferredPoint;

            // A few ULPs are allowed for harmless floating-point rounding, but the
            // threshold is intentionally tight so that small genuine slopes are not
            // mistaken for a flat direction.
            double scale = Math.Max(1.0, Math.Max(Math.Abs(minimum), Math.Abs(maximum)));
            double flatTolerance = 4.0 * machineEpsilon * scale;
            return maximum - minimum <= flatTolerance;
        }

        private static void Consider(Func<double, double> function, double point, ref double bestPoint, ref double bestValue)
        {
            double value = SafeEvaluate(function, point);
            if (value < bestValue) { bestValue = value; bestPoint = point; }
        }

        private static double SafeEvaluate(Func<double, double> function, double value)
        {
            try
            {
                double result = function(value);
                return IsFinite(result) ? result : double.PositiveInfinity;
            }
            catch { return double.PositiveInfinity; }
        }

        private static double Evaluate(Func<double, double, double> function, double x, double y)
        {
            try { return function(x, y); }
            catch { return double.NaN; }
        }

        private static void EnsureFinite(double value, string name)
        {
            if (!IsFinite(value)) throw new ArgumentException(name + " должно быть конечным числом.");
        }

        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private sealed class SearchResult
        {
            public double Point;
            public double Value;
            public bool PotentialMultimodality;
            public bool IsFlat;
        }
    }
}
