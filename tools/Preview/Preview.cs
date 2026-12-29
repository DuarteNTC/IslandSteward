using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using IslandSteward.Data;
using IslandSteward.Game;
using IslandSteward.Planning;
using IslandSteward.Windows;

internal sealed class Host : IDashboardHost
{
    public IslandSnapshot? Snapshot { get; set; }
    public Plan? Plan { get; set; }
    public AgendaPlan? Agenda { get; set; }
    public PasturePlan? Pasture { get; set; }
    public DateTime? PastureAt { get; set; } = DateTime.UtcNow;
    public bool Analyzing { get; set; }
    public void AnalyzeAnimals() => Analyzing = true;
    public bool ForecastWorks { get; set; } = true;
    public IslandData Data { get; } = IslandData.Load();
    public WorkshopData Workshops { get; } = WorkshopData.Load();
    public bool Live { get; set; } = true;
    public bool Calculating => false;
    public bool CanWalk { get; set; } = true;
    public string? RunningJob { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? LastError { get; set; }
    public IReadOnlyList<string> Log { get; set; } = [];
    public int GranaryDays => 7;
    public bool ShowDoneGoals { get; set; }
    public FarmSettings Farm { get; } = new() { Items = new() { ["Island Clay"] = 100, ["Island Hemp"] = 300 } };
    public void SaveFarm() { }
    public void Start(JobKind job) { }
    public void Stop() { }
    public void Dismiss() { }
    public IReadOnlyList<JobReport> Reports { get; set; } = [];
    public bool NewReport { get; set; }
    public void Recalculate() { }
    public void OpenSettings() { }
    public void ShowOnMap(float x, float y, string name) { }
    public ImTextureID? ItemIcon(uint item) => null;
    public ImTextureID? Logo { get; set; }
}

internal static unsafe class Preview
{
    private sealed class Font(ImFontPtr font) : IDisposable
    {
        public IDisposable Push()
        {
            ImGui.PushFont(font);
            return this;
        }

        public void Dispose() => ImGui.PopFont();
    }

    public static void Draw(string[] args)
    {
        var width = args.Length > 3 ? int.Parse(args[3]) : 1000;
        var height = args.Length > 4 ? int.Parse(args[4]) : 800;
        var scale = args.Length > 5 ? float.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : 1;
        var heading = args.Length > 6 ? float.Parse(args[6], System.Globalization.CultureInfo.InvariantCulture) : 1.18f; // other fonts have other line heights
        var text = args.Length > 7 ? float.Parse(args[7], System.Globalization.CultureInfo.InvariantCulture) : 16;
        var host = new Host { Snapshot = JsonSerializer.Deserialize<IslandSnapshot>(File.ReadAllText(args[0])) };
        host.Plan = new Planner(host.Data).Build(host.Snapshot!);
        host.Agenda = new AgendaPlanner(host.Data, host.Workshops).Build(host.Snapshot!, host.Plan, args.Length > 2 ? DateTime.Parse(args[2]).ToUniversalTime() : DateTime.UtcNow, 8);
        host.Pasture = new AgendaPlanner(host.Data, host.Workshops).BuildPasture(host.Snapshot!, host.Plan, host.Agenda!, args.Length > 2 ? DateTime.Parse(args[2]).ToUniversalTime() : DateTime.UtcNow);
        var steady = args[1] == "steady";
        if (!steady)
            Directory.CreateDirectory(args[1]);

        ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DisplaySize = new Vector2(width, height);
        io.DeltaTime = 1 / 60f;
        var assets = Directory.GetDirectories(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "dalamudAssets")).First(d => File.Exists(Path.Combine(d, "UIRes", "NotoSansCJKjp-Medium.otf")));
        ImFontPtr Load(string file, float size, ushort[]? range = null)
        {
            fixed (ushort* r = range)
                return io.Fonts.AddFontFromFileTTF(Path.Combine(assets, "UIRes", file), size * scale, null, r);
        }

        ushort[] icons = [0xE000, 0xF8FF, 0];
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(icons, System.Runtime.InteropServices.GCHandleType.Pinned); // ImGui reads the range when it builds
        Load("NotoSansCJKjp-Medium.otf", text);
        Ui.TitleFont = new Font(Load("NotoSansCJKjp-Medium.otf", 24)).Push;
        Ui.HeadingFont = new Font(Load("NotoSansCJKjp-Medium.otf", 16 * heading)).Push;
        Ui.IconFont = new Font(Load("FontAwesome710FreeSolid.otf", 16, icons)).Push;
        io.Fonts.Build();
        var atlas = Enumerable.Range(0, io.Fonts.Textures.Size).Select(i => Atlas(io.Fonts, i)).Append(Decode("logo.png")).ToArray(); // big atlases have several textures
        host.Logo = new ImTextureID((nint)atlas.Length);
        pin.Free();

        var dashboard = new Dashboard(host);
        var box = new QuestionBox();
        SpendQuestion? question = null;
        var now = DateTime.Now;
        host.Reports = [Example(), new JobReport { Name = "Tending the crops", Start = now.AddHours(-3), End = now.AddHours(-3).AddSeconds(41), Cowries = -24, Exp = 80, Steps = [new() { Name = "Tending the crops", State = StepState.Done, Lines = ["Sowed 2 plots."] }] }];
        if (steady)
        {
            if (args.Length > 10)
            {
                var (w, h) = (int.Parse(args[9]), int.Parse(args[10]));
                foreach (var (kickWidth, kickHeight, kicks) in new[] { (w, h, 0), (500, h, 1), (w, 300, 2), (w, h - 20, 1) })
                {
                    Console.WriteLine($"from {kickWidth}x{kickHeight}");
                    Trace(Enum.Parse<Dashboard.Page>(args[8]), w, h, kickWidth, kickHeight, kicks);
                }

                return;
            }

            CheckSteady();
            return;
        }

        foreach (var page in Enum.GetValues<Dashboard.Page>())
            Shot(page.ToString(), page);
        if (width == 1000 && height == 1300)
        {
            // The mouse over an open item and one that is not, then two items added and one taken off the list by clicking.
            io.AddMousePosEvent(265, 675);
            Shot("Farm-ready", Dashboard.Page.Farm);
            io.AddMousePosEvent(265, 1105);
            Shot("Farm-hover", Dashboard.Page.Farm);
            foreach (var (x, y) in new[] { (265, 675), (265, 647), (455, 588) })
            {
                io.AddMousePosEvent(x, y);
                Frame();
                io.AddMouseButtonEvent(0, true);
                Frame();
                io.AddMouseButtonEvent(0, false);
                Frame();
            }

            io.AddMousePosEvent(-1000, -1000);
            Console.WriteLine("List after three clicks: " + string.Join(", ", host.Farm.Items));
            Shot("Farm-picked", Dashboard.Page.Farm);
        }

        host.Farm.Route = "Jellyfish, Coral, Laver, Squid";
        Shot("Farm-route", Dashboard.Page.Farm);
        host.Farm.Route = null;
        host.Farm.Sell = true;
        Shot("Farm-sell", Dashboard.Page.Farm);
        Shot("History-report", Dashboard.Page.History);
        host.NewReport = true;
        host.LastError = "Finish and upgrade buildings: Workshop 3: level II: Its sign does not offer an upgrade.";
        Shot("Today-report", Dashboard.Page.Today);
        host.LastError = null;
        host.NewReport = false;
        question = new(SpendKind.Granaries, "Send the granaries?", [("Granary 1 to Wild Woods, 5 more days", 250), ("Granary 2 to Fatal Falls, 5 more days", 250)], 1045);
        Shot("Question", Dashboard.Page.Today);
        question = null;
        var animals = host.Pasture;
        host.Pasture = null;
        Shot("Pasture-waiting", Dashboard.Page.Pasture);
        host.Pasture = animals! with { Animals = [.. animals!.Animals.Select((a, i) => a with { Have = a.Have + a.Catch, Catch = 0, Extra = i < 2 ? 1 : 0, Urgent = 0 })] };
        Shot("Pasture-full", Dashboard.Page.Pasture);
        host.Pasture = animals with { Animals = [.. animals.Animals.Select(a => a with { Extra = a.Have })] };
        Shot("Pasture-swap", Dashboard.Page.Pasture);
        host.Pasture = animals;
        host.Farm.End = FarmEnd.Time;
        host.Farm.After = FarmAfter.ShutDown;
        Shot("Farm-time", Dashboard.Page.Farm);
        question = new(SpendKind.Plants, "Replace plants?", [("1 plot of Wheat: Popoto instead, for the craft of Wed 30 Dec, 13:00", 0), ("2 plots of Parsnip: Onion instead, for the craft of Thu 31 Dec, 09:00", 0)], 0);
        Shot("Question-plants", Dashboard.Page.Shopping);
        question = new(SpendKind.Seeds, "Buy seeds?", [("1 Paprika Seeds", 2), .. new[] { "Tomato Seeds", "Leek Set", "Eggplant Seeds", "Corn Seeds", "Radish Seeds", "Runner Bean Seeds", "Beet Seeds" }.Select(x => ($"2 {x}, for your stock", 4))], 24806);
        Shot("Question-seeds", Dashboard.Page.Today);
        question = null;
        var real = host.Snapshot!;
        host.Snapshot = real with { Rank = 15, VisionRow = 37 };
        Shot("Quests-ready", Dashboard.Page.Quests);
        host.Snapshot = real with { Rank = 15, VisionRow = 37, QuestsAccepted = [70299], QuestSteps = new() { [70299] = 3 } };
        Shot("Quests-journal", Dashboard.Page.Quests);
        host.Snapshot = real;
        host.RunningJob = "Tending the crops";
        host.Status = "Sowing, plot 7";
        Shot("Today-running", Dashboard.Page.Today);
        host.RunningJob = null;
        host.Live = false;
        Shot("Today-problem", Dashboard.Page.Today);

        JobReport Example() => new()
        {
            Name = "Do everything", Start = now, End = now.AddSeconds(104), Cowries = -506, Exp = 240,
            Steps =
            [
                new() { Name = "Choose the crafts", State = StepState.Done, Lines = ["Crafts chosen for about 22,814 cowries this week and next.", "From your animals: 6 Sanctuary Fang, 2 Sanctuary Fleece, 8 Sanctuary Fur", "To grow: 6 Wheat, 6 Popoto, 6 Onion, 12 Paprika, 12 Isleberry"] },
                new() { Name = "Feed animals", State = StepState.Done, Lines = ["Fed 1 of 1 animals."] },
                new() { Name = "Tend crops", State = StepState.Done, Lines = ["Bought 3 Wheat Seeds for 6 cowries.", "Sowed 2 plots.", "Watered 17 of 17 plots."] },
                new() { Name = "Finish and upgrade buildings", State = StepState.Problem, Lines = ["Workshop 3: level II: Its sign does not offer an upgrade."] },
                new() { Name = "Fill the agenda", State = StepState.Waiting },
            ],
        };

        void Shot(string name, Dashboard.Page page)
        {
            dashboard.Current = page;
            for (var frame = 0; frame < 15; frame++)
                Frame();

            Png(Path.Combine(args[1], name + ".png"), Raster(ImGui.GetDrawData(), width, height, atlas), width, height);
            Console.WriteLine(name);
        }

        // Shows what a page does over time after the window got this size: "trace <page> <width> <height>" behind the fonts.
        void Trace(Dashboard.Page page, int w, int h, int kickWidth, int kickHeight, int kicks)
        {
            dashboard.Current = page;
            (width, height) = ((int)(kickWidth * scale), (int)(kickHeight * scale));
            for (var frame = 0; frame < kicks; frame++)
                Frame();
            (width, height) = ((int)(w * scale), (int)(h * scale));
            var last = 0;
            for (var frame = 0; frame < 300; frame++)
            {
                Frame();
                var shape = Shape(ImGui.GetDrawData());
                if (shape != last)
                    Console.WriteLine($"frame {frame}: changed, boxes {string.Join(" ", new[] { "loopcards", "loops", "farmitems" }.Select(g => $"{g} {Ui.PanelHeight(g)}"))}");
                last = shape;
            }
        }

        // Nothing changes on the island here, so once a window has settled, every frame must be equal to the one before. If not, it flickers.
        void CheckSteady()
        {
            var (sizes, bad) = (0, new List<string>());

            // STEADY_PART=0/2 and 1/2 check half of the pages each, so they can run at the same time.
            var part = (Environment.GetEnvironmentVariable("STEADY_PART") ?? "0/1").Split('/').Select(int.Parse).ToArray();
            var pages = Enum.GetValues<Dashboard.Page>().Where(p => (int)p % part[1] == part[0]).ToArray();
            foreach (var w in new[] { 500, 740, 780, 860, 1000, 1300 })
            {
                for (var h = 300; h <= 1100; h += 20)
                {
                    foreach (var page in pages)
                    foreach (var (kickWidth, kickHeight, kicks, wheel) in new[] { (w, h, 0, 0), (500, h, 1, 0), (w, 300, 2, 0), (w, h - 20, 1, 0), (w, h, 0, 1), (w, h, 0, 3) })
                    {
                        // Resizing a window, or a font that finishes loading, can start a flicker that never ends.
                        dashboard.Current = page;
                        (width, height) = ((int)(kickWidth * scale), (int)(kickHeight * scale));
                        for (var frame = 0; frame < kicks; frame++)
                            Frame();
                        (width, height) = ((int)(w * scale), (int)(h * scale));
                        for (var frame = 0; frame < wheel; frame++)
                            Scroll(-1);

                        // The scrollbar goes away a few frames after everything fits, and the boxes follow. That takes up to 11 frames.
                        for (var frame = 0; frame < 14; frame++)
                            Frame();
                        var before = Shape(ImGui.GetDrawData());
                        var same = true;
                        for (var frame = 0; frame < 8; frame++)
                        {
                            Frame();
                            same &= Shape(ImGui.GetDrawData()) == before;
                        }

                        if (wheel > 0)
                            Scroll(100);

                        sizes++;
                        if (!same)
                            bad.Add($"{page} {w}x{h}");
                    }
                }
            }

            Console.WriteLine($"scale {scale}, headings {heading}, text {text}: {bad.Count} of {sizes} flicker. {string.Join(", ", bad.GroupBy(b => b.Split('x')[0]).Select(g => $"{g.Key}: {g.Count()}, first {g.First()}"))}");
            Environment.ExitCode = bad.Count > 0 ? 1 : 0;
        }

        // The first frame tells ImGui what the mouse is over, the second one scrolls it. Then the mouse leaves again.
        void Scroll(float lines)
        {
            io.MousePos = new Vector2(width - (3 * scale), height / 2f);
            Frame();
            io.MouseWheel = lines;
            Frame();
            io.MouseWheel = 0;
            io.MousePos = new Vector2(-float.MaxValue);
            Frame();
        }

        void Frame()
        {
            io.DisplaySize = new Vector2(width, height);
            ImGui.NewFrame();
            Ui.Scale = scale;
            Ui.PushTheme();
            ImGui.SetNextWindowPos(Vector2.Zero);
            ImGui.SetNextWindowSize(new Vector2(width, height));
            ImGui.Begin("Island Steward");
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 10) * scale);
            dashboard.Draw();
            ImGui.PopStyleVar();
            ImGui.End();
            if (question != null)
            {
                ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Ui.Size(18, 16));
                ImGui.SetNextWindowPos(new Vector2(width, height) / 2, ImGuiCond.Always, new Vector2(.5f));
                ImGui.SetNextWindowFocus();
                ImGui.Begin("Island Steward asks", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse);
                box.Draw(question, (_, _) => { });
                ImGui.End();
                ImGui.PopStyleVar();
            }

            Ui.PopTheme();
            ImGui.Render();
        }
    }

    private static int Shape(ImDrawDataPtr data)
    {
        var hash = default(HashCode);
        for (var l = 0; l < data.CmdListsCount; l++)
        {
            var list = new ImDrawListPtr(data.CmdLists[l]);
            hash.AddBytes(new ReadOnlySpan<byte>(list.VtxBuffer.Data, list.VtxBuffer.Size * sizeof(ImDrawVert)));
            for (var c = 0; c < list.CmdBuffer.Size; c++)
                hash.Add(list.CmdBuffer[c].ClipRect);
        }

        return hash.ToHashCode();
    }

    private static (nint Pixels, int Width, int Height) Atlas(ImFontAtlasPtr fonts, int index)
    {
        byte* pixels;
        int width, height, bytes;
        fonts.GetTexDataAsRGBA32(index, &pixels, &width, &height, &bytes);
        fonts.SetTexID(index, new ImTextureID((nint)index + 1));
        return ((nint)pixels, width, height);
    }

    /// <summary>Reads an embedded 8-bit RGBA PNG.</summary>
    private static (nint Pixels, int Width, int Height) Decode(string resource)
    {
        using var stream = typeof(Preview).Assembly.GetManifestResourceStream(resource)!;
        var file = new byte[stream.Length];
        stream.ReadExactly(file);
        int Number(int at) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
        int width = Number(16), height = Number(20), line = width * 4;
        if (file[24] != 8 || file[25] != 6)
            throw new NotSupportedException(resource + " is not an 8-bit RGBA PNG");
        using var packed = new MemoryStream();
        for (var at = 8; at < file.Length; at += Number(at) + 12)
        {
            if (System.Text.Encoding.ASCII.GetString(file, at + 4, 4) == "IDAT")
                packed.Write(file, at + 8, Number(at));
        }

        packed.Position = 0;
        using var z = new ZLibStream(packed, CompressionMode.Decompress);
        var pixels = (byte*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)(line * height));
        for (var y = 0; y < height; y++)
        {
            var filter = z.ReadByte();
            for (var x = 0; x < line; x++)
            {
                int left = x < 4 ? 0 : pixels[(y * line) + x - 4], up = y == 0 ? 0 : pixels[((y - 1) * line) + x], corner = x < 4 || y == 0 ? 0 : pixels[((y - 1) * line) + x - 4];
                int guess = left + up - corner, a = Math.Abs(guess - left), b = Math.Abs(guess - up), c = Math.Abs(guess - corner);
                pixels[(y * line) + x] = (byte)(z.ReadByte() + (filter switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => a <= b && a <= c ? left : b <= c ? up : corner, _ => 0 }));
            }
        }

        return ((nint)pixels, width, height);
    }

    /// <summary>A small software version of ImGui's renderer: triangles, clip rectangles, one texture.</summary>
    private static byte[] Raster(ImDrawDataPtr data, int width, int height, (nint Pixels, int Width, int Height)[] atlas)
    {
        var image = new float[width * height * 3];
        for (var l = 0; l < data.CmdListsCount; l++)
        {
            var list = new ImDrawListPtr(data.CmdLists[l]);
            for (var c = 0; c < list.CmdBuffer.Size; c++)
            {
                var cmd = list.CmdBuffer[c];
                var clip = cmd.ClipRect;
                var (pixels, tw, th) = atlas[(int)cmd.TextureId.Handle - 1];
                var texture = (byte*)pixels;
                for (var e = 0; e < cmd.ElemCount; e += 3)
                {
                    ImDrawVert V(int i) => list.VtxBuffer[(int)(cmd.VtxOffset + list.IdxBuffer[(int)cmd.IdxOffset + e + i])];
                    Triangle(V(0), V(1), V(2), clip, texture, tw, th);
                }
            }
        }

        return image.Select(v => (byte)Math.Clamp((v * 255) + .5f, 0, 255)).ToArray();

        void Triangle(ImDrawVert a, ImDrawVert b, ImDrawVert c, Vector4 clip, byte* texture, int tw, int th)
        {
            var area = Cross(a.Pos, b.Pos, c.Pos);
            if (area == 0)
                return;
            var x0 = (int)Math.Max(Math.Max(0, clip.X), MathF.Floor(Math.Min(a.Pos.X, Math.Min(b.Pos.X, c.Pos.X))));
            var x1 = (int)Math.Min(Math.Min(width, clip.Z), MathF.Ceiling(Math.Max(a.Pos.X, Math.Max(b.Pos.X, c.Pos.X))));
            var y0 = (int)Math.Max(Math.Max(0, clip.Y), MathF.Floor(Math.Min(a.Pos.Y, Math.Min(b.Pos.Y, c.Pos.Y))));
            var y1 = (int)Math.Min(Math.Min(height, clip.W), MathF.Ceiling(Math.Max(a.Pos.Y, Math.Max(b.Pos.Y, c.Pos.Y))));
            for (var y = y0; y < y1; y++)
            {
                for (var x = x0; x < x1; x++)
                {
                    var p = new Vector2(x + .5f, y + .5f);
                    float wa = Cross(b.Pos, c.Pos, p) / area, wb = Cross(c.Pos, a.Pos, p) / area, wc = 1 - wa - wb;
                    if (!Inside(wa, b.Pos, c.Pos) || !Inside(wb, c.Pos, a.Pos) || !Inside(wc, a.Pos, b.Pos))
                        continue;
                    var uv = (a.Uv * wa) + (b.Uv * wb) + (c.Uv * wc);
                    var color = ((Rgba(a.Col) * wa) + (Rgba(b.Col) * wb) + (Rgba(c.Col) * wc)) * Sample(uv, texture, tw, th);
                    var alpha = color.W;
                    var o = ((y * width) + x) * 3;
                    image[o] += (color.X - image[o]) * alpha;
                    image[o + 1] += (color.Y - image[o + 1]) * alpha;
                    image[o + 2] += (color.Z - image[o + 2]) * alpha;
                }
            }

            // Pixels exactly on a shared edge must belong to one triangle only.
            bool Inside(float w, Vector2 from, Vector2 to)
            {
                if (w != 0)
                    return w > 0;
                var edge = area > 0 ? to - from : from - to;
                return edge.Y < 0 || (edge.Y == 0 && edge.X > 0);
            }
        }

        static Vector4 Sample(Vector2 uv, byte* texture, int tw, int th)
        {
            float x = Math.Clamp((uv.X * tw) - .5f, 0, tw - 1), y = Math.Clamp((uv.Y * th) - .5f, 0, th - 1);
            int ix = (int)x, iy = (int)y, jx = Math.Min(ix + 1, tw - 1), jy = Math.Min(iy + 1, th - 1);
            float fx = x - ix, fy = y - iy;
            Vector4 A(int px, int py) => Rgba(((uint*)texture)[(py * tw) + px]);
            return (((A(ix, iy) * (1 - fx)) + (A(jx, iy) * fx)) * (1 - fy)) + (((A(ix, jy) * (1 - fx)) + (A(jx, jy) * fx)) * fy);
        }

        static float Cross(Vector2 a, Vector2 b, Vector2 c) => ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        static Vector4 Rgba(uint c) => new Vector4(c & 255, c >> 8 & 255, c >> 16 & 255, c >> 24) / 255;
    }

    private static void Png(string file, byte[] rgb, int width, int height)
    {
        using var output = File.Create(file);
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 2);
        Chunk("IHDR", header);
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Fastest, true))
        {
            for (var y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(rgb, y * width * 3, width * 3);
            }
        }

        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);

        void Chunk(string type, byte[] body)
        {
            var all = System.Text.Encoding.ASCII.GetBytes(type).Concat(body).ToArray();
            var number = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
            output.Write(number);
            output.Write(all);
            var crc = uint.MaxValue;
            foreach (var b in all)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }

            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            output.Write(number);
        }
    }
}
