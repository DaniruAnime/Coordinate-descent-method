using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CoordinateDescentWinFormsMono
{
    public sealed class MainForm : Form
    {
        private TextBox functionBox, x0Box, y0Box, xMinBox, xMaxBox, yMinBox, yMaxBox, epsilonBox, iterationsBox;
        private DataGridView historyGrid;
        private CoordinateDescentPlot plot;
        private Label resultSummary;
        private ToolStripStatusLabel statusLabel;
        private ToolStripMenuItem calculateItem, cancelItem, clearItem;
        private CancellationTokenSource cancellation;
        private bool isBusy;

        private static readonly Color WindowColor = Color.FromArgb(238, 239, 236);
        private static readonly Color SurfaceColor = Color.White;
        private static readonly Color HeaderColor = Color.FromArgb(226, 229, 232);
        private static readonly Color BorderColor = Color.FromArgb(190, 195, 199);
        private static readonly Color AccentColor = Color.FromArgb(48, 105, 166);
        private static readonly Color TextColor = Color.FromArgb(35, 40, 45);
        private static readonly Color MutedTextColor = Color.FromArgb(105, 111, 117);

        public MainForm()
        {
            Text = "Метод покоординатного спуска";
            Width = 1380;
            Height = 940;
            MinimumSize = new Size(1050, 760);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = WindowColor;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            BuildInterface();
            SetExample(false);
            FormClosing += delegate { if (cancellation != null) cancellation.Cancel(); };
        }

        private void BuildInterface()
        {
            MenuStrip menu = BuildMenu();
            StatusStrip status = new StatusStrip();
            status.SizingGrip = false;
            status.BackColor = HeaderColor;
            status.ForeColor = TextColor;
            statusLabel = new ToolStripStatusLabel("Готово. Задайте функцию и начальную точку.") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            status.Items.Add(statusLabel);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = WindowColor;
            root.Padding = new Padding(10, 7, 10, 7);
            root.ColumnCount = 1;
            root.RowCount = 6;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 124F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 43F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 57F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 43F));

            root.Controls.Add(CreateSectionTitle("Параметры оптимизации", "Введите целевую функцию двух переменных, начальную точку и прямоугольную область поиска."), 0, 0);
            root.Controls.Add(BuildInputPanel(), 0, 1);

            Panel summaryPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(247, 248, 249), Padding = new Padding(9, 0, 9, 0) };
            resultSummary = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = MutedTextColor,
                Text = "Результат появится после расчёта. Координатный минимум не обязательно является глобальным минимумом."
            };
            summaryPanel.Controls.Add(resultSummary);
            root.Controls.Add(summaryPanel, 0, 2);

            Panel plotCard = CreateSurfacePanel();
            plot = new CoordinateDescentPlot { Dock = DockStyle.Fill, Margin = new Padding(0) };
            plotCard.Controls.Add(plot);
            root.Controls.Add(plotCard, 0, 3);

            root.Controls.Add(CreateSectionTitle("История итераций", "Точка после каждого полного прохода по координатам X и Y; начальное приближение отображается как итерация 0."), 0, 4);
            Panel historyCard = CreateSurfacePanel();
            historyGrid = new DataGridView();
            ConfigureHistoryGrid();
            historyCard.Controls.Add(historyGrid);
            root.Controls.Add(historyCard, 0, 5);

            Controls.Add(root);
            Controls.Add(status);
            Controls.Add(menu);
            MainMenuStrip = menu;
        }

        private Panel BuildInputPanel()
        {
            Panel panel = CreateSurfacePanel();
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 4, 6, 4),
                ColumnCount = 5,
                RowCount = 2,
                BackColor = SurfaceColor
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            functionBox = CreateFieldCell(layout, 0, 0, "Целевая функция f(x,y)", "(x-2)^2 + 2*(y+1)^2");
            x0Box = CreateFieldCell(layout, 1, 0, "Начальное x₀", "-4");
            y0Box = CreateFieldCell(layout, 2, 0, "Начальное y₀", "4");
            epsilonBox = CreateFieldCell(layout, 3, 0, "Точность ε", "0.00001");
            iterationsBox = CreateFieldCell(layout, 4, 0, "Максимум итераций (≤ 20000)", "500");
            xMinBox = CreateFieldCell(layout, 0, 1, "X min", "-5");
            xMaxBox = CreateFieldCell(layout, 1, 1, "X max", "5");
            yMinBox = CreateFieldCell(layout, 2, 1, "Y min", "-5");
            yMaxBox = CreateFieldCell(layout, 3, 1, "Y max", "5");

            Label hint = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = MutedTextColor,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8F),
                Text = "Умножение: 2*x. Функции: sin, cos, exp, ln, sqrt, abs."
            };
            layout.Controls.Add(hint, 4, 1);
            panel.Controls.Add(layout);
            return panel;
        }

        private TextBox CreateFieldCell(TableLayoutPanel layout, int column, int row, string labelText, string value)
        {
            Panel field = new Panel { Dock = DockStyle.Fill, Margin = new Padding(4, 1, 5, 1), BackColor = SurfaceColor };
            Label label = new Label
            {
                Text = labelText,
                Dock = DockStyle.Top,
                Height = 18,
                ForeColor = TextColor,
                TextAlign = ContentAlignment.MiddleLeft
            };
            TextBox box = new TextBox
            {
                Text = value,
                Dock = DockStyle.Bottom,
                Height = 25,
                TextAlign = HorizontalAlignment.Left,
                BorderStyle = BorderStyle.FixedSingle
            };
            field.Controls.Add(box);
            field.Controls.Add(label);
            layout.Controls.Add(field, column, row);
            return box;
        }

        private MenuStrip BuildMenu()
        {
            MenuStrip menu = new MenuStrip { BackColor = HeaderColor, ForeColor = TextColor };
            ToolStripMenuItem file = new ToolStripMenuItem("Файл");
            file.DropDownItems.Add(new ToolStripMenuItem("Выход", null, delegate { Close(); }));

            ToolStripMenuItem actions = new ToolStripMenuItem("Действия");
            calculateItem = new ToolStripMenuItem("Рассчитать", null, async delegate { await CalculateAsync(); });
            cancelItem = new ToolStripMenuItem("Отменить расчёт", null, delegate { if (cancellation != null) cancellation.Cancel(); }) { Enabled = false };
            clearItem = new ToolStripMenuItem("Очистить результаты", null, delegate { ClearResults(); });
            ToolStripMenuItem examples = new ToolStripMenuItem("Примеры функций");
            examples.DropDownItems.Add(new ToolStripMenuItem("Квадратичная функция", null, delegate { SetExample(true); }));
            examples.DropDownItems.Add(new ToolStripMenuItem("Функция Розенброка", null, delegate { SetRosenbrock(); }));
            actions.DropDownItems.Add(calculateItem);
            actions.DropDownItems.Add(cancelItem);
            actions.DropDownItems.Add(new ToolStripSeparator());
            actions.DropDownItems.Add(clearItem);
            actions.DropDownItems.Add(examples);

            menu.Items.Add(file);
            menu.Items.Add(actions);
            return menu;
        }

        private void ConfigureHistoryGrid()
        {
            historyGrid.Dock = DockStyle.Fill;
            historyGrid.BackgroundColor = SurfaceColor;
            historyGrid.BorderStyle = BorderStyle.None;
            historyGrid.AllowUserToAddRows = false;
            historyGrid.AllowUserToDeleteRows = false;
            historyGrid.AllowUserToResizeRows = false;
            historyGrid.ReadOnly = true;
            historyGrid.RowHeadersVisible = false;
            historyGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            historyGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            historyGrid.RowTemplate.Height = 27;
            historyGrid.ScrollBars = ScrollBars.Both;
            historyGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            historyGrid.MultiSelect = false;
            historyGrid.DefaultCellStyle.Font = new Font("Segoe UI", 8.5F);
            historyGrid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(207, 224, 240);
            historyGrid.DefaultCellStyle.SelectionForeColor = TextColor;
            historyGrid.ColumnHeadersDefaultCellStyle.BackColor = HeaderColor;
            historyGrid.EnableHeadersVisualStyles = false;
            AddHistoryColumn("Итерация", 80);
            AddHistoryColumn("X", 150);
            AddHistoryColumn("Y", 150);
            AddHistoryColumn("f(x,y)", 180);
            AddHistoryColumn("|ΔX|", 130);
            AddHistoryColumn("|ΔY|", 130);
            AddHistoryColumn("|Δf|", 150);
        }

        private void AddHistoryColumn(string title, int width)
        {
            DataGridViewTextBoxColumn column = new DataGridViewTextBoxColumn();
            column.HeaderText = title;
            column.Width = width;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            historyGrid.Columns.Add(column);
        }

        private async Task CalculateAsync()
        {
            if (isBusy) return;
            OptimizationProblem problem;
            Func<double, double, double> function;
            try
            {
                function = ExpressionParser.Parse(functionBox.Text);
                problem = new OptimizationProblem
                {
                    Function = function,
                    X0 = ParseDouble(x0Box, "Начальное x₀"),
                    Y0 = ParseDouble(y0Box, "Начальное y₀"),
                    XMin = ParseDouble(xMinBox, "X min"),
                    XMax = ParseDouble(xMaxBox, "X max"),
                    YMin = ParseDouble(yMinBox, "Y min"),
                    YMax = ParseDouble(yMaxBox, "Y max"),
                    Epsilon = ParseDouble(epsilonBox, "Точность ε"),
                    MaxIterations = ParseInt(iterationsBox, "Максимум итераций (≤ 20000)")
                };
                CoordinateDescentSolver.Validate(problem);
                double initialValue = function(problem.X0, problem.Y0);
                if (!CoordinateDescentSolver.IsFinite(initialValue))
                    throw new ArgumentException("Функция не определена в начальной точке. Проверьте область определения.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Некорректные входные данные", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                statusLabel.Text = "Расчёт не запущен: проверьте входные данные.";
                return;
            }

            ClearGridOnly();
            plot.SetView(function, problem.XMin, problem.XMax, problem.YMin, problem.YMax, null, false, 0, 0, 0);
            resultSummary.Text = "Выполняется покоординатный спуск…";
            statusLabel.Text = "Расчёт выполняется в фоновой задаче. Интерфейс остаётся доступным.";
            SetBusy(true);
            cancellation = new CancellationTokenSource();
            try
            {
                OptimizationResult result = await Task.Run(() => CoordinateDescentSolver.Solve(problem, cancellation.Token));
                ShowResult(result, function, problem);
            }
            catch (OperationCanceledException)
            {
                statusLabel.Text = "Расчёт отменён пользователем.";
                resultSummary.Text = "Вычисление остановлено до выполнения критерия сходимости.";
            }
            catch (Exception ex)
            {
                statusLabel.Text = "Ошибка вычисления.";
                MessageBox.Show(this, ex.Message, "Ошибка метода", MessageBoxButtons.OK, MessageBoxIcon.Error);
                resultSummary.Text = "Результат не получен. Проверьте формулу и область поиска.";
            }
            finally
            {
                if (cancellation != null) { cancellation.Dispose(); cancellation = null; }
                SetBusy(false);
            }
        }

        private void ShowResult(OptimizationResult result, Func<double, double, double> function, OptimizationProblem problem)
        {
            historyGrid.Rows.Clear();
            foreach (IterationRecord row in result.History)
            {
                historyGrid.Rows.Add(
                    row.Iteration.ToString(CultureInfo.InvariantCulture),
                    FormatNumber(row.X), FormatNumber(row.Y), FormatNumber(row.Value),
                    FormatNumber(row.DeltaX), FormatNumber(row.DeltaY), FormatNumber(row.DeltaValue));
            }
            if (historyGrid.Rows.Count > 0) historyGrid.FirstDisplayedScrollingRowIndex = historyGrid.Rows.Count - 1;
            plot.SetView(function, problem.XMin, problem.XMax, problem.YMin, problem.YMax,
                result.Path, true, result.X, result.Y, result.Value);

            string state = result.Converged ? "Сходимость достигнута" : "Лимит итераций достигнут";
            resultSummary.Text = state + ": x = " + FormatNumber(result.X) +
                "; y = " + FormatNumber(result.Y) +
                "; f(x,y) = " + FormatNumber(result.Value) +
                "; итераций: " + (result.History.Count - 1) +
                "; время: " + result.ElapsedMilliseconds.ToString("F3", CultureInfo.InvariantCulture) + " мс.";
            statusLabel.Text = result.Message + " Глобальный минимум не гарантируется.";
        }

        private void SetBusy(bool busy)
        {
            isBusy = busy;
            calculateItem.Enabled = !busy;
            cancelItem.Enabled = busy;
            clearItem.Enabled = !busy;
        }

        private void ClearResults()
        {
            if (isBusy) return;
            ClearGridOnly();
            RefreshPlotPreview();
            resultSummary.Text = "Результаты очищены. Входные параметры сохранены.";
            statusLabel.Text = "Готово к новому расчёту.";
        }

        private void ClearGridOnly()
        {
            historyGrid.Rows.Clear();
        }

        private void SetExample(bool resetStatus)
        {
            if (isBusy) return;
            functionBox.Text = "(x-2)^2 + 2*(y+1)^2";
            x0Box.Text = "-4"; y0Box.Text = "4";
            xMinBox.Text = "-5"; xMaxBox.Text = "5";
            yMinBox.Text = "-5"; yMaxBox.Text = "5";
            epsilonBox.Text = "0.00001"; iterationsBox.Text = "500";
            if (resetStatus) ClearResults();
            else
            {
                RefreshPlotPreview();
                statusLabel.Text = "Загружен пример: f(x,y)=(x-2)^2+2(y+1)^2. Ожидаемый минимум: (2; -1).";
            }
        }

        private void SetRosenbrock()
        {
            if (isBusy) return;
            functionBox.Text = "100*(y-x^2)^2 + (1-x)^2";
            x0Box.Text = "-1.2"; y0Box.Text = "1";
            xMinBox.Text = "-2"; xMaxBox.Text = "2";
            yMinBox.Text = "-1"; yMaxBox.Text = "3";
            epsilonBox.Text = "0.00001"; iterationsBox.Text = "2000";
            ClearResults();
            RefreshPlotPreview();
            statusLabel.Text = "Загружена функция Розенброка. Известный минимум: (1; 1), f = 0.";
        }


        private void RefreshPlotPreview()
        {
            try
            {
                Func<double, double, double> function = ExpressionParser.Parse(functionBox.Text);
                double xmin = ParseDouble(xMinBox, "X min");
                double xmax = ParseDouble(xMaxBox, "X max");
                double ymin = ParseDouble(yMinBox, "Y min");
                double ymax = ParseDouble(yMaxBox, "Y max");
                if (xmin < xmax && ymin < ymax)
                    plot.SetView(function, xmin, xmax, ymin, ymax, null, false, 0, 0, 0);
            }
            catch
            {
                plot.SetView(null, -5, 5, -5, 5, null, false, 0, 0, 0);
            }
        }

        private static Label CreateSectionTitle(string title, string subtitle)
        {
            Label label = new Label();
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.ForeColor = TextColor;
            label.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            label.Text = title + "  —  " + subtitle;
            return label;
        }

        private static Panel CreateSurfacePanel()
        {
            return new Panel { Dock = DockStyle.Fill, BackColor = SurfaceColor, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(1) };
        }

        private static double ParseDouble(TextBox box, string field)
        {
            string text = (box.Text ?? String.Empty).Trim().Replace(',', '.');
            double value;
            if (!Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("Поле «" + field + "» должно содержать конечное число.");
            return value;
        }

        private static int ParseInt(TextBox box, string field)
        {
            int value;
            if (!Int32.TryParse((box.Text ?? String.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new ArgumentException("Поле «" + field + "» должно содержать целое число.");
            return value;
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("G10", CultureInfo.InvariantCulture);
        }
    }
}
