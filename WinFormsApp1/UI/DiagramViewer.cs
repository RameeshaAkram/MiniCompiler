using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace WinFormsApp1.UI;

public sealed record DiagramNode(string Id, string Label, bool IsAccepting = false, bool IsCircular = false)
{
    public List<DiagramNode> Children { get; init; } = [];
}

public sealed record DiagramEdge(string From, string To, string Label);

public sealed class DiagramModel
{
    public List<DiagramNode> Nodes { get; } = [];
    public List<DiagramEdge> Edges { get; } = [];
    public bool IsTree { get; init; }
    public string StartNode { get; init; } = string.Empty;
}

public sealed class DiagramViewer : UserControl
{
    private readonly FlowLayoutPanel toolbar = new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
    private readonly Panel viewport = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
    private readonly DiagramCanvas canvas;
    private readonly ComboBox focusSelector = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 125 };
    private DiagramModel model = new();
    private HashSet<string> highlightedEdges = new(StringComparer.Ordinal);
    private string? focusedState;
    private float zoom = 1F;

    public DiagramViewer()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        canvas = new DiagramCanvas(this) { Location = Point.Empty };
        viewport.Controls.Add(canvas);
        Controls.Add(viewport);
        Controls.Add(toolbar);
        AddButton("−", () => SetZoom(zoom / 1.2F));
        AddButton("+", () => SetZoom(zoom * 1.2F));
        AddButton("Fit to window", FitToWindow);
        AddButton("Save as PNG", SavePng);
        toolbar.Controls.Add(new Label { Text = "Focus state:", AutoSize = true, Margin = new Padding(8, 7, 2, 0) });
        focusSelector.SelectedIndexChanged += (_, _) =>
        {
            focusedState = focusSelector.SelectedItem as string;
            RenderModel();
        };
        toolbar.Controls.Add(focusSelector);
        Resize += (_, _) => { if (zoom < 0.2F) FitToWindow(); };
    }

    public void ShowGraph(DiagramModel value, IEnumerable<(int From, int To)>? highlightedPath = null)
    {
        model = value;
        highlightedEdges = highlightedPath?.Select(edge => EdgeKey(edge.From.ToString(), edge.To.ToString())).ToHashSet(StringComparer.Ordinal) ?? new(StringComparer.Ordinal);
        focusedState = null;
        focusSelector.Items.Clear();
        focusSelector.Items.Add("All states");
        foreach (var node in model.Nodes.Where(node => node.Id.StartsWith("I", StringComparison.Ordinal)))
            focusSelector.Items.Add(node.Id);
        focusSelector.SelectedIndex = 0;
        focusSelector.Visible = !model.IsTree && focusSelector.Items.Count > 1;
        RenderModel();
        FitToWindow();
    }

    public void ShowTree(DiagramNode root)
    {
        model = new DiagramModel { IsTree = true, StartNode = root.Id };
        AddTree(root, null);
        highlightedEdges.Clear();
        focusedState = null;
        focusSelector.Visible = false;
        RenderModel();
        FitToWindow();
    }

    public void ClearDiagram()
    {
        model = new DiagramModel();
        highlightedEdges.Clear();
        focusedState = null;
        focusSelector.Items.Clear();
        focusSelector.Visible = false;
        RenderModel();
    }

    private void AddTree(DiagramNode node, string? parent)
    {
        model.Nodes.Add(node);
        if (parent is not null) model.Edges.Add(new DiagramEdge(parent, node.Id, string.Empty));
    }

    public void ShowTreeRecursive(DiagramNode root)
    {
        model = new DiagramModel { IsTree = true, StartNode = root.Id };
        var ids = new HashSet<string>(StringComparer.Ordinal);
        AddRecursive(root, null, ids);
        highlightedEdges.Clear();
        focusSelector.Visible = false;
        RenderModel();
        FitToWindow();
    }

    private void AddRecursive(DiagramNode node, string? parent, HashSet<string> ids)
    {
        var id = node.Id;
        while (!ids.Add(id)) id += "_";
        var actual = node with { Id = id };
        model.Nodes.Add(actual);
        if (parent is not null) model.Edges.Add(new DiagramEdge(parent, id, string.Empty));
        foreach (var child in node.Children) AddRecursive(child, id, ids);
    }

    private void RenderModel()
    {
        var visible = VisibleModel();
        canvas.SetDiagram(visible.Model, visible.Highlights, zoom);
    }

    private (DiagramModel Model, HashSet<string> Highlights) VisibleModel()
    {
        if (focusedState is null || focusedState == "All states") return (model, highlightedEdges);
        var included = new HashSet<string>(StringComparer.Ordinal) { focusedState };
        foreach (var edge in model.Edges.Where(edge => edge.From == focusedState || edge.To == focusedState))
        {
            included.Add(edge.From);
            included.Add(edge.To);
        }
        var filtered = new DiagramModel { StartNode = model.StartNode };
        filtered.Nodes.AddRange(model.Nodes.Where(node => included.Contains(node.Id)));
        filtered.Edges.AddRange(model.Edges.Where(edge => included.Contains(edge.From) && included.Contains(edge.To)));
        return (filtered, highlightedEdges);
    }

    private void AddButton(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, Margin = new Padding(2) };
        button.Click += (_, _) => action();
        toolbar.Controls.Add(button);
    }

    private void SetZoom(float value)
    {
        zoom = Math.Clamp(value, 0.03F, 4F);
        RenderModel();
    }

    private void FitToWindow()
    {
        if (canvas.LogicalSize.Width <= 0 || canvas.LogicalSize.Height <= 0 || viewport.ClientSize.Width <= 0 || viewport.ClientSize.Height <= 0) return;
        zoom = Math.Clamp(Math.Min((viewport.ClientSize.Width - 30F) / canvas.LogicalSize.Width,
            (viewport.ClientSize.Height - 30F) / canvas.LogicalSize.Height), 0.03F, 1F);
        RenderModel();
        viewport.AutoScrollPosition = Point.Empty;
    }

    private void SavePng()
    {
        if (model.Nodes.Count == 0) return;
        using var dialog = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", DefaultExt = "png", FileName = "compiler-diagram.png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        canvas.SaveImage(dialog.FileName, VisibleModel().Model, VisibleModel().Highlights);
    }

    private static string EdgeKey(string from, string to) => $"{from}>{to}";

    private sealed class DiagramCanvas : Panel
    {
        private readonly DiagramViewer owner;
        private DiagramModel diagram = new();
        private HashSet<string> highlights = new(StringComparer.Ordinal);
        private float scale = 1F;
        private Point dragStart;
        private Point initialScroll;
        private Dictionary<string, RectangleF> bounds = new(StringComparer.Ordinal);
        public SizeF LogicalSize { get; private set; } = new(1, 1);

        public DiagramCanvas(DiagramViewer viewer)
        {
            owner = viewer;
            DoubleBuffered = true;
            BackColor = Color.White;
            TabStop = true;
            MouseWheel += HandleWheel;
            MouseDown += HandleMouseDown;
            MouseMove += HandleMouseMove;
            MouseUp += (_, _) => { if (Capture) Capture = false; };
        }

        public void SetDiagram(DiagramModel value, HashSet<string> highlightEdges, float zoom)
        {
            diagram = value;
            highlights = highlightEdges;
            scale = zoom;
            bounds = CalculateLayout(diagram, out var size);
            LogicalSize = size;
            Size = new Size(Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale)));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            e.Graphics.ScaleTransform(scale, scale);
            Draw(e.Graphics, diagram, highlights, bounds, LogicalSize);
        }

        public void SaveImage(string path, DiagramModel value, HashSet<string> edgeHighlights)
        {
            var imageBounds = CalculateLayout(value, out var imageSize);
            using var bitmap = new Bitmap(Math.Max(1, (int)Math.Ceiling(imageSize.Width)), Math.Max(1, (int)Math.Ceiling(imageSize.Height)));
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.White);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Draw(graphics, value, edgeHighlights, imageBounds, imageSize);
            bitmap.Save(path, ImageFormat.Png);
        }

        private void HandleWheel(object? sender, MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                owner.SetZoom(owner.zoom * (e.Delta > 0 ? 1.1F : 1F / 1.1F));
                return;
            }
            var position = owner.viewport.AutoScrollPosition;
            var scrollY = Math.Max(0, -position.Y - (e.Delta > 0 ? 90 : -90));
            owner.viewport.AutoScrollPosition = new Point(-position.X, scrollY);
        }

        private void HandleMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Capture = true;
            dragStart = Cursor.Position;
            initialScroll = owner.viewport.AutoScrollPosition;
        }

        private void HandleMouseMove(object? sender, MouseEventArgs e)
        {
            if (!Capture || (Control.MouseButtons & MouseButtons.Left) == 0) return;
            var current = Cursor.Position;
            owner.viewport.AutoScrollPosition = new Point(-initialScroll.X - (current.X - dragStart.X),
                -initialScroll.Y - (current.Y - dragStart.Y));
        }

        private static Dictionary<string, RectangleF> CalculateLayout(DiagramModel model, out SizeF size)
        {
            var result = new Dictionary<string, RectangleF>(StringComparer.Ordinal);
            if (model.Nodes.Count == 0) { size = new SizeF(900, 600); return result; }
            if (model.IsTree) return LayoutTree(model, out size);

            var levels = new Dictionary<string, int>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            var start = model.StartNode.Length > 0 ? model.StartNode : model.Nodes[0].Id;
            levels[start] = 0;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var edge in model.Edges.Where(edge => edge.From == current).OrderBy(edge => edge.Label, StringComparer.Ordinal))
                    if (!levels.ContainsKey(edge.To)) { levels[edge.To] = levels[current] + 1; queue.Enqueue(edge.To); }
            }
            foreach (var node in model.Nodes) if (!levels.ContainsKey(node.Id)) levels[node.Id] = 0;
            var groups = model.Nodes.GroupBy(node => levels[node.Id]).OrderBy(group => group.Key).ToList();
            var circular = model.Nodes.All(node => node.IsCircular);
            var nodeWidth = circular ? 120F : 330F;
            var horizontalGap = circular ? 100F : 120F;
            const float verticalGap = 34;
            var maxX = 0F;
            var maxY = 0F;
            foreach (var group in groups)
            {
                var y = 72F;
                foreach (var node in group.OrderBy(node => ParseNumber(node.Id)).ThenBy(node => node.Id, StringComparer.Ordinal))
                {
                    var lines = node.Label.Split('\n').Length;
                    var height = circular ? 120F : Math.Max(78, 54 + lines * 18);
                    var x = 40 + group.Key * (nodeWidth + horizontalGap);
                    result[node.Id] = new RectangleF(x, y, nodeWidth, height);
                    y += height + verticalGap;
                    maxX = Math.Max(maxX, x + nodeWidth);
                    maxY = Math.Max(maxY, y);
                }
            }
            size = new SizeF(Math.Max(500, maxX + 60), Math.Max(400, maxY + 40));
            return result;
        }

        private static Dictionary<string, RectangleF> LayoutTree(DiagramModel model, out SizeF size)
        {
            var children = model.Edges.GroupBy(edge => edge.From).ToDictionary(group => group.Key, group => group.Select(edge => edge.To).ToList(), StringComparer.Ordinal);
            var leafCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            int CountLeaves(string id)
            {
                if (!children.TryGetValue(id, out var childIds) || childIds.Count == 0) return leafCounts[id] = 1;
                return leafCounts[id] = childIds.Sum(CountLeaves);
            }
            var root = model.StartNode.Length > 0 ? model.StartNode : model.Nodes[0].Id;
            CountLeaves(root);
            var positions = new Dictionary<string, PointF>(StringComparer.Ordinal);
            var xIndex = 0;
            void Place(string id, int depth)
            {
                var node = model.Nodes.FirstOrDefault(item => item.Id == id);
                if (node is null) return;
                if (!children.TryGetValue(id, out var childIds) || childIds.Count == 0)
                {
                    positions[id] = new PointF(70 + xIndex++ * 220, 45 + depth * 135);
                    return;
                }
                var before = xIndex;
                foreach (var child in childIds) Place(child, depth + 1);
                var firstX = positions[childIds[0]].X;
                var lastX = positions[childIds[^1]].X;
                positions[id] = new PointF((firstX + lastX) / 2, 45 + depth * 135);
                if (xIndex == before) positions[id] = new PointF(70 + xIndex++ * 220, 45 + depth * 135);
            }
            Place(root, 0);
            var result = new Dictionary<string, RectangleF>(StringComparer.Ordinal);
            foreach (var node in model.Nodes)
            {
                if (!positions.TryGetValue(node.Id, out var point)) continue;
                var width = Math.Max(115, Math.Min(205, node.Label.Length * 8 + 30));
                result[node.Id] = new RectangleF(point.X - width / 2, point.Y, width, 56);
            }
            size = new SizeF(Math.Max(600, (xIndex + 1) * 220), Math.Max(450, (positions.Values.Max(point => point.Y) + 150)));
            return result;
        }

        private static void Draw(Graphics graphics, DiagramModel model, HashSet<string> highlights,
            IReadOnlyDictionary<string, RectangleF> nodeBounds, SizeF logicalSize)
        {
            using var background = new SolidBrush(Color.White);
            graphics.FillRectangle(background, 0, 0, logicalSize.Width, logicalSize.Height);
            using var edgePen = new Pen(Color.FromArgb(80, 100, 120), 1.8F) { EndCap = LineCap.ArrowAnchor };
            using var highlightedPen = new Pen(Color.FromArgb(35, 150, 75), 3F) { EndCap = LineCap.ArrowAnchor };
            using var edgeFont = new Font("Segoe UI", 9F, FontStyle.Bold);
            using var labelBackground = new SolidBrush(Color.White);
            foreach (var edge in model.Edges)
            {
                if (!nodeBounds.TryGetValue(edge.From, out var from) || !nodeBounds.TryGetValue(edge.To, out var to)) continue;
                var key = $"{edge.From}>{edge.To}";
                var pen = highlights.Contains(key) ? highlightedPen : edgePen;
                if (edge.From == edge.To)
                {
                    var loopStart = new PointF(from.Right - 24, from.Top + 8);
                    var loopEnd = new PointF(from.Right - 24, from.Bottom - 8);
                    var loopX = from.Right + 42;
                    graphics.DrawLines(pen, [loopStart, new PointF(loopX, loopStart.Y), new PointF(loopX, loopEnd.Y), loopEnd]);
                    if (edge.Label.Length > 0)
                    {
                        var measured = graphics.MeasureString(edge.Label, edgeFont);
                        var labelX = loopX + 3;
                        var labelY = (loopStart.Y + loopEnd.Y) / 2 - measured.Height / 2;
                        graphics.FillRectangle(labelBackground, labelX - 2, labelY - 1, measured.Width + 4, measured.Height + 2);
                        graphics.DrawString(edge.Label, edgeFont, Brushes.Black, labelX, labelY);
                    }
                    continue;
                }
                PointF start;
                PointF end;
                if (to.Left >= from.Right)
                {
                    start = new PointF(from.Right, from.Top + from.Height / 2);
                    end = new PointF(to.Left, to.Top + to.Height / 2);
                }
                else if (to.Top >= from.Bottom)
                {
                    start = new PointF(from.Left + from.Width / 2, from.Bottom);
                    end = new PointF(to.Left + to.Width / 2, to.Top);
                }
                else
                {
                    start = new PointF(from.Left + from.Width / 2, from.Top);
                    end = new PointF(to.Left + to.Width / 2, to.Bottom);
                }
                if (model.IsTree)
                {
                    var middleY = (start.Y + end.Y) / 2;
                    graphics.DrawLines(pen, [start, new PointF(start.X, middleY), new PointF(end.X, middleY), end]);
                }
                else
                {
                    var middleX = (start.X + end.X) / 2;
                    graphics.DrawLines(pen, [start, new PointF(middleX, start.Y), new PointF(middleX, end.Y), end]);
                    if (edge.Label.Length > 0)
                    {
                        var label = edge.Label;
                        var measured = graphics.MeasureString(label, edgeFont);
                        var labelX = middleX - measured.Width / 2;
                        var labelY = (start.Y + end.Y) / 2 - measured.Height / 2;
                        graphics.FillRectangle(labelBackground, labelX - 3, labelY - 1, measured.Width + 6, measured.Height + 2);
                        graphics.DrawString(label, edgeFont, Brushes.Black, labelX, labelY);
                    }
                }
            }

            using var nodeFont = new Font("Consolas", 9F);
            using var blue = new SolidBrush(Color.FromArgb(225, 239, 252));
            using var green = new SolidBrush(Color.FromArgb(220, 245, 225));
            using var border = new Pen(Color.FromArgb(35, 105, 175), 2F);
            foreach (var node in model.Nodes)
            {
                if (!nodeBounds.TryGetValue(node.Id, out var rect)) continue;
                var fill = node.IsAccepting ? green : blue;
                if (node.IsCircular)
                {
                    graphics.FillEllipse(fill, rect);
                    graphics.DrawEllipse(border, rect);
                    graphics.DrawString(node.Label, nodeFont, Brushes.Black, rect,
                        new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                    if (node.IsAccepting)
                    {
                        using var innerPen = new Pen(Color.FromArgb(35, 130, 75), 1.4F);
                        graphics.DrawEllipse(innerPen, RectangleF.Inflate(rect, -7, -7));
                    }
                }
                else
                {
                    graphics.FillRoundedRectangle(fill, rect, 10);
                    graphics.DrawRoundedRectangle(border, rect, 10);
                    var textRect = RectangleF.Inflate(rect, -8, -6);
                    graphics.DrawString(node.Label, nodeFont, Brushes.Black, textRect);
                }
            }
            if (model.StartNode.Length > 0 && nodeBounds.TryGetValue(model.StartNode, out var startNode))
            {
                using var startPen = new Pen(Color.FromArgb(35, 105, 175), 2F) { EndCap = LineCap.ArrowAnchor };
                graphics.DrawLine(startPen, startNode.Left - 48, startNode.Top + startNode.Height / 2,
                    startNode.Left - 3, startNode.Top + startNode.Height / 2);
                graphics.DrawString("start", edgeFont, Brushes.Black, startNode.Left - 48, startNode.Top + startNode.Height / 2 - 22);
            }
        }

        private static int ParseNumber(string id)
        {
            var digits = new string(id.Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out var number) ? number : int.MaxValue;
        }
    }
}

internal static class GraphicsExtensions
{
    public static void FillRoundedRectangle(this Graphics graphics, Brush brush, RectangleF rectangle, float radius)
    {
        using var path = RoundedRectangle(rectangle, radius);
        graphics.FillPath(brush, path);
    }

    public static void DrawRoundedRectangle(this Graphics graphics, Pen pen, RectangleF rectangle, float radius)
    {
        using var path = RoundedRectangle(rectangle, radius);
        graphics.DrawPath(pen, path);
    }

    private static GraphicsPath RoundedRectangle(RectangleF rectangle, float radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
