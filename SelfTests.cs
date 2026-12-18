using System;
using System.Threading;

namespace CoordinateDescentWinFormsMono
{
    internal static class SelfTests
    {
        private static int failures;

        public static int Run()
        {
            failures = 0;
            Console.WriteLine("=== Coordinate Descent self-tests ===");
            TestParser();
            TestQuadraticBowl();
            TestFlatYDirectionPreservesCoordinate();
            TestFlatXDirectionPreservesCoordinate();
            TestBoundaryMinimum();
            TestInitialPointValidation();
            TestInvalidExpression();
            TestMaximumIterationLimit();
            TestCancellation();
            Console.WriteLine("=== Result: " + failures + " failure(s) ===");
            return failures;
        }

        private static void TestParser()
        {
            Func<double, double, double> f = ExpressionParser.Parse("(x-2)^2 + 2*(y+1)^2");
            AssertNear("Parser quadratic expression", 0.0, f(2.0, -1.0), 1e-12);
            Func<double, double, double> trig = ExpressionParser.Parse("sin(pi/2)+cos(0)+sqrt(9)+ln(e)");
            AssertNear("Parser functions/constants", 6.0, trig(0, 0), 1e-12);
        }

        private static void TestQuadraticBowl()
        {
            OptimizationProblem p = CreateProblem("(x-2)^2 + 2*(y+1)^2", -4, 4, -5, 5, -5, 5, 1e-5, 500);
            OptimizationResult r = CoordinateDescentSolver.Solve(p, CancellationToken.None);
            Assert("Quadratic bowl converged", r.Converged);
            AssertNear("Quadratic bowl x", 2.0, r.X, 2e-5);
            AssertNear("Quadratic bowl y", -1.0, r.Y, 2e-5);
            AssertNear("Quadratic bowl f", 0.0, r.Value, 1e-9);
            Assert("History includes initial point", r.History.Count >= 2 && r.History[0].Iteration == 0);
        }

        private static void TestFlatYDirectionPreservesCoordinate()
        {
            OptimizationProblem p = CreateProblem("x^2", -40, 4, -50, 50, -50, 50, 1e-5, 500);
            OptimizationResult r = CoordinateDescentSolver.Solve(p, CancellationToken.None);
            Assert("Flat Y direction converged", r.Converged);
            AssertNear("Flat Y direction preserves starting Y", 4.0, r.Y, 0.0);
            AssertNear("Flat Y direction x minimum", 0.0, r.X, 2e-5);
            AssertNear("Flat Y direction function value", 0.0, r.Value, 1e-9);
            Assert("Flat Y direction reported", r.FlatYDirection);
        }

        private static void TestFlatXDirectionPreservesCoordinate()
        {
            OptimizationProblem p = CreateProblem("y^2", -3, 40, -50, 50, -50, 50, 1e-5, 500);
            OptimizationResult r = CoordinateDescentSolver.Solve(p, CancellationToken.None);
            Assert("Flat X direction converged", r.Converged);
            AssertNear("Flat X direction preserves starting X", -3.0, r.X, 0.0);
            AssertNear("Flat X direction y minimum", 0.0, r.Y, 2e-5);
            AssertNear("Flat X direction function value", 0.0, r.Value, 1e-9);
            Assert("Flat X direction reported", r.FlatXDirection);
        }

        private static void TestBoundaryMinimum()
        {
            OptimizationProblem p = CreateProblem("(x-10)^2+(y+1)^2", 0, 0, -2, 2, -2, 2, 1e-5, 500);
            OptimizationResult r = CoordinateDescentSolver.Solve(p, CancellationToken.None);
            Assert("Boundary minimum converged", r.Converged);
            AssertNear("Boundary minimum x", 2.0, r.X, 2e-5);
            AssertNear("Boundary minimum y", -1.0, r.Y, 2e-5);
        }

        private static void TestInitialPointValidation()
        {
            OptimizationProblem p = CreateProblem("x^2+y^2", 3, 0, -2, 2, -2, 2, 1e-4, 100);
            bool thrown = false;
            try { CoordinateDescentSolver.Solve(p, CancellationToken.None); }
            catch (ArgumentException) { thrown = true; }
            Assert("Initial point outside bounds rejected", thrown);
        }

        private static void TestInvalidExpression()
        {
            bool thrown = false;
            try { ExpressionParser.Parse("x + unknown(y)"); }
            catch (FormatException) { thrown = true; }
            Assert("Unknown function rejected", thrown);
        }

        private static void TestMaximumIterationLimit()
        {
            OptimizationProblem p = CreateProblem("(x-1.234567)^2+(y-2.345678)^2", -4, -4, -5, 5, -5, 5, 1e-12, 1);
            OptimizationResult r = CoordinateDescentSolver.Solve(p, CancellationToken.None);
            Assert("Iteration limit reported", !r.Converged && r.History.Count == 2);
        }

        private static void TestCancellation()
        {
            CancellationTokenSource source = new CancellationTokenSource();
            source.Cancel();
            bool thrown = false;
            try
            {
                OptimizationProblem p = CreateProblem("x^2+y^2", 2, 2, -5, 5, -5, 5, 1e-6, 100);
                CoordinateDescentSolver.Solve(p, source.Token);
            }
            catch (OperationCanceledException) { thrown = true; }
            Assert("Cancellation token honored", thrown);
            source.Dispose();
        }

        private static OptimizationProblem CreateProblem(string expression, double x0, double y0,
            double xmin, double xmax, double ymin, double ymax, double epsilon, int iterations)
        {
            return new OptimizationProblem
            {
                Function = ExpressionParser.Parse(expression), X0 = x0, Y0 = y0,
                XMin = xmin, XMax = xmax, YMin = ymin, YMax = ymax,
                Epsilon = epsilon, MaxIterations = iterations
            };
        }

        private static void Assert(string name, bool condition)
        {
            if (condition) Console.WriteLine("[PASS] " + name);
            else { Console.WriteLine("[FAIL] " + name); failures++; }
        }

        private static void AssertNear(string name, double expected, double actual, double tolerance)
        {
            bool ok = !double.IsNaN(actual) && !double.IsInfinity(actual) && Math.Abs(expected - actual) <= tolerance;
            if (ok) Console.WriteLine("[PASS] " + name + " = " + actual.ToString("G10", System.Globalization.CultureInfo.InvariantCulture));
            else { Console.WriteLine("[FAIL] " + name + ": expected " + expected + ", actual " + actual); failures++; }
        }
    }
}
