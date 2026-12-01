using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JacquardStudio;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "jacquard-smoke-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            var pixels = new byte[] { 0, 255, 255, 255, 0, 0 };
            var image = BitmapSource.Create(3, 2, 96, 96, PixelFormats.Gray8, null, pixels, 3);
            var bmp = new BmpBitmapEncoder(); bmp.Frames.Add(BitmapFrame.Create(image));
            string bmpPath = Path.Combine(dir, "sample.bmp");
            using (var f = File.Create(bmpPath)) bmp.Save(f);
            var tiff = new TiffBitmapEncoder(); tiff.Frames.Add(BitmapFrame.Create(image)); tiff.Frames.Add(BitmapFrame.Create(image));
            string tiffPath = Path.Combine(dir, "pages.tif");
            using (var f = File.Create(tiffPath)) tiff.Save(f);
            var a = ImageLoader.Load(bmpPath, 0);
            Check(a.Format == "BMP" && a.Image.PixelWidth == 3 && a.Image.PixelHeight == 2 && a.PageCount == 1, "BMP dimensions and format");
            var b = ImageLoader.Load(tiffPath, 1);
            Check(b.Format == "TIFF" && b.PageIndex == 1 && b.PageCount == 2, "TIFF page selection");
            var extracted = new byte[6]; b.Image.CopyPixels(extracted, 3, 0);
            Check(extracted.SequenceEqual(pixels), "pixel values retained");
            Expect<ArgumentOutOfRangeException>(() => ImageLoader.Load(tiffPath, 2));
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            string pngPath = Path.Combine(dir, "disguised.bmp"); using (var f = File.Create(pngPath)) png.Save(f);
            Check(ImageLoader.Load(pngPath, 0).Format == "PNG", "PNG detected by image signature");
            var jpeg = new JpegBitmapEncoder(); jpeg.Frames.Add(BitmapFrame.Create(image)); string jpegPath = Path.Combine(dir, "sample.jpg"); using (var f = File.Create(jpegPath)) jpeg.Save(f);
            Check(ImageLoader.Load(jpegPath, 0).Format == "JPEG", "JPEG input");
            string webpPath = Path.Combine(dir, "sample.webp"); using (var bitmap = new SkiaSharp.SKBitmap(3, 2)) using (var skImage = SkiaSharp.SKImage.FromBitmap(bitmap)) using (var data = skImage.Encode(SkiaSharp.SKEncodedImageFormat.Webp, 90)) using (var f = File.Create(webpPath)) data.SaveTo(f);
            Check(ImageLoader.Load(webpPath, 0).Format == "WebP", "WebP input");
            string legacyAi = Path.Combine(dir, "legacy.ai"); File.WriteAllText(legacyAi, "%!PS-Adobe-3.0"); Expect<NotSupportedException>(() => ImageLoader.Load(legacyAi, 0));
            Expect<FileNotFoundException>(() => ImageLoader.Load(Path.Combine(dir, "missing.bmp"), 0));
            var pipeline = new WorkflowSession(b.Image);
            Expect<InvalidOperationException>(() => pipeline.ApplyColors(50));
            pipeline.ApplySize(6, 4);
            Check(pipeline.Resized!.PixelWidth == 6 && pipeline.Resized.PixelHeight == 4, "size stage output");
            string resizedPath = Path.Combine(dir, "resized.bmp");
            ImageExporter.Save(pipeline.Resized!, resizedPath, false, new[] { bmpPath });
            Check(ImageLoader.Load(resizedPath, 0).Image.PixelWidth == 6, "export size stage");
            pipeline.ApplyColors(50);
            string colorsPath = Path.Combine(dir, "colors.tif");
            ImageExporter.Save(pipeline.ColorPreview!, colorsPath, true, new[] { bmpPath });
            Check(ImageLoader.Load(colorsPath, 0).Image.PixelHeight == 4, "export color stage");
            Check(pipeline.Palette!.Width == 6 && pipeline.Palette.Height == 4, "color stage uses resized output");
            pipeline.AssignPattern(0, new WeavePattern(1, 1, new byte[] { 0 }));
            Check(!pipeline.CanSave, "cannot save with an unassigned pattern");
            pipeline.AssignPattern(1, new WeavePattern(1, 1, new byte[] { 255 }));
            Check(pipeline.CanSave && pipeline.PatternPreview!.PixelWidth == 6, "pattern stage output");
            string projectPath = Path.Combine(dir, "test.sam");
            var projectState = new ProjectState(pipeline, "sample.bmp", "7", "4", "50", "Patterns", false, 2, new string?[] { "black.bmp", "white.tif" });
            ProjectFile.Save(projectPath, projectState, new[] { bmpPath });
            var restored = ProjectFile.Load(projectPath);
            Check(restored.Session.CanSave && restored.Session.Resized!.PixelWidth == 6 && restored.Session.Palette!.Indices.SequenceEqual(pipeline.Palette!.Indices), "SAM exact resize and palette");
            Check(restored.WidthInput == "7" && restored.HeightInput == "4" && restored.Stage == "Patterns" && restored.MachineFormatIndex == 2, "SAM pending inputs and stage");
            Check(restored.PatternNames.SequenceEqual(new string?[] { "black.bmp", "white.tif" }) && restored.Session.Patterns[1]!.Values.SequenceEqual(new byte[] {255}), "SAM embedded patterns");
            var beforeProject = new byte[6 * 4 * 4]; var afterProject = new byte[6 * 4 * 4];
            pipeline.PatternPreview!.CopyPixels(beforeProject, 24, 0); restored.Session.PatternPreview!.CopyPixels(afterProject, 24, 0);
            Check(beforeProject.SequenceEqual(afterProject), "SAM exact pattern preview");
            string legacySam = Path.Combine(dir, "legacy-v1.sam"); File.Copy(projectPath, legacySam);
            using (var zip = ZipFile.Open(legacySam, ZipArchiveMode.Update))
            {
                var entryManifest = zip.GetEntry("manifest.json")!; string json; using (var reader = new StreamReader(entryManifest.Open())) json = reader.ReadToEnd();
                entryManifest.Delete(); var replacement = zip.CreateEntry("manifest.json"); using var writer = new StreamWriter(replacement.Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":1"));
            }
            Check(ProjectFile.Load(legacySam).Session.CanSave, "legacy SAM version one loads");
            string legacyV2 = Path.Combine(dir, "legacy-v2.sam"); File.Copy(projectPath, legacyV2);
            using (var zip = ZipFile.Open(legacyV2, ZipArchiveMode.Update))
            {
                var old = zip.GetEntry("manifest.json")!; string json; using (var reader = new StreamReader(old.Open())) json = reader.ReadToEnd();
                old.Delete(); var replacement = zip.CreateEntry("manifest.json"); using var writer = new StreamWriter(replacement.Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":2"));
            }
            Check(ProjectFile.Load(legacyV2).Session.CanSave, "legacy SAM version two loads");
            Expect<IOException>(() => ProjectFile.Save(projectPath, projectState, new[] { projectPath }));
            string broken = Path.Combine(dir, "broken.sam"); File.WriteAllBytes(broken, new byte[] { 1, 2, 3 });
            Expect<InvalidDataException>(() => ProjectFile.Load(broken));
            var sourceOnly = new WorkflowSession(b.Image);
            string firstProject = Path.Combine(dir, "source-only.sam");
            ProjectFile.Save(firstProject, new ProjectState(sourceOnly, "sample.bmp", "3", "2", "50", "Size", true, 0, Array.Empty<string?>()), Array.Empty<string>());
            Check(ProjectFile.Load(firstProject).Session.Resized is null, "SAM source-only project");
            string patternsPath = Path.Combine(dir, "patterns.bmp");
            ImageExporter.Save(pipeline.PatternPreview!, patternsPath, false, new[] { bmpPath });
            Check(ImageLoader.Load(patternsPath, 0).Image.PixelWidth == 6, "export pattern stage");
            Expect<IOException>(() => ImageExporter.Save(pipeline.PatternPreview!, bmpPath, false, new[] { bmpPath }));
            Expect<ArgumentException>(() => ImageExporter.Save(pipeline.PatternPreview!, Path.Combine(dir, "fake.jc5"), false, new[] { bmpPath }));
            Check(!File.Exists(Path.Combine(dir, "fake.jc5")), "machine extension not created");
            // Small asymmetric raster exercises bit order, vertical direction and non-byte-aligned width.
            byte[] encoded = Jc5Codec.Encode(image, "test.jc5");
            var decoded = Jc5Codec.Decode(encoded); var roundTrip = new byte[6]; decoded.CopyPixels(roundTrip, 3, 0);
            Check(roundTrip.SequenceEqual(pixels), "JC5 lossless hook-map roundtrip");
            Check(encoded[^2] == 0x06 && encoded[^1] == 0x01, "JC5 bottom-up LSB-first black bits and zero padding");
            byte[] legacy = (byte[])encoded.Clone(); legacy[^2] = 0x60; legacy[^1] = 0x80;
            var legacyImage = Jc5Codec.Decode(legacy, true); var legacyPixels = new byte[6]; legacyImage.CopyPixels(legacyPixels, 3, 0);
            Check(legacyPixels.SequenceEqual(pixels), "explicit import of version 006 bit order");
            var projectWithJc6 = new ProjectState(pipeline, "sample.bmp", "6", "4", "50", "Machine", false, 4, new string?[] { "black.bmp", "white.bmp" });
            string jc6ProjectPath = Path.Combine(dir, "jc6.sam"); ProjectFile.Save(jc6ProjectPath, projectWithJc6, Array.Empty<string>());
            Check(ProjectFile.Load(jc6ProjectPath).MachineFormatIndex == 4, "SAM remembers JC6 selection");
            Expect<InvalidDataException>(() => Jc5Codec.Decode(encoded[..^1]));
            Expect<ArgumentException>(() => Jc5Codec.Encode(image, "نام"));
            string jcPath = Path.Combine(dir, "test.jc5"); Jc5Codec.Save(image, jcPath, new[] { bmpPath });
            Check(Jc5Codec.Load(jcPath).PixelWidth == 3, "JC5 file load and save");
            Expect<IOException>(() => Jc5Codec.Save(image, jcPath, new[] { jcPath }));
            Expect<ArgumentException>(() => Jc5Codec.Save(image, Path.Combine(dir, "test.zc5"), Array.Empty<string>()));
            string jc6Path = Path.Combine(dir, "test.jc6"); Jc5Codec.Save(image, jc6Path, Array.Empty<string>());
            Check(Jc5Codec.Load(jc6Path).PixelWidth == 3, "sample-profile JC6 file load and save");
            // User-provided DesignScope exports, retained independently of the mutable uploaded archive.
            string repository = Directory.GetCurrentDirectory();
            while (!Directory.Exists(Path.Combine(repository, "tests", "fixtures"))) repository = Path.GetDirectoryName(repository) ?? throw new Exception("Reference fixtures missing");
            foreach (var sample in new[] { ("sample-1344.jc5", 1344), ("sample-1204.jc5", 1204) })
            {
                byte[] reference = File.ReadAllBytes(Path.Combine(repository, "tests", "fixtures", sample.Item1));
                var map = Jc5Codec.Decode(reference);
                Check(map.PixelWidth == sample.Item2 && map.PixelHeight == 1203, "DesignScope JC5 dimensions");
                byte[] regenerated = Jc5Codec.Encode(map, "test.jc5"); int stride = (sample.Item2 + 7) / 8, rasterLength = stride * map.PixelHeight;
                int oldOffset = reference.Length - rasterLength, newOffset = regenerated.Length - rasterLength;
                for (int y = 0; y < map.PixelHeight; y++)
                for (int x = 0; x < sample.Item2; x++)
                {
                    int index = y * stride + x / 8, mask = 0x80 >> (x % 8);
                    Check((reference[oldOffset + index] & mask) == (regenerated[newOffset + index] & mask), "DesignScope declared hook bits");
                }
            }
            // Independent DesignScope oracle: full hook raster AND pixel map for both exported controller samples.
            var vectorInput = ImageLoader.Load(Path.Combine(repository, "tests", "fixtures", "vector-curves.pdf"), 0);
            var vectorSession = new WorkflowSession(vectorInput.Image, vectorInput.Vector); vectorSession.ApplySize(211, 177); var vectorPixels = new byte[211 * 177 * 4]; vectorSession.Resized!.CopyPixels(vectorPixels, 211 * 4, 0);
            var vectorColors = Enumerable.Range(0, 211 * 177).Select(i => (vectorPixels[4*i+2] << 16) | (vectorPixels[4*i+1] << 8) | vectorPixels[4*i]).Distinct().OrderBy(i => i).ToArray();
            Check(vectorColors.SequenceEqual(new[] { 0x0000FF, 0xFF0000, 0xFFFFFF }), "direct PDF curve rasterization without anti-aliased edge colors");
            string vectorProject = Path.Combine(dir, "vector-project.sam"); ProjectFile.Save(vectorProject, new ProjectState(vectorSession, "curves.pdf", "211", "177", "50", "Size", false, 0, Array.Empty<string?>()), Array.Empty<string>());
            var reopenedVector = ProjectFile.Load(vectorProject).Session; reopenedVector.ApplySize(211, 177); var restoredVectorPixels = new byte[vectorPixels.Length]; reopenedVector.Resized!.CopyPixels(restoredVectorPixels, 211 * 4, 0);
            Check(reopenedVector.Vector is not null && vectorPixels.SequenceEqual(restoredVectorPixels), "SAM embeds vector source and rerenders identical curves after reopen");
            string pdfVectorV13 = Path.Combine(dir, "pdf-vector-v13.sam"); File.Copy(vectorProject, pdfVectorV13);
            using (var zip = ZipFile.Open(pdfVectorV13, ZipArchiveMode.Update))
            {
                var manifest = zip.GetEntry("manifest.json")!; string json; using (var reader = new StreamReader(manifest.Open())) json = reader.ReadToEnd();
                manifest.Delete(); using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":13"));
            }
            var reopenedV13 = ProjectFile.Load(pdfVectorV13).Session; reopenedV13.ApplySize(211, 177); var v13Pixels = new byte[vectorPixels.Length]; reopenedV13.Resized!.CopyPixels(v13Pixels, 211 * 4, 0);
            Check(reopenedV13.Vector is { SvgMarkup: null, PageIndex: 0 } && vectorPixels.SequenceEqual(v13Pixels), "SAM v13 PDF vector sources remain compatible after adding SVG storage in v14");
            var vectorAi = Path.Combine(dir, "curves.ai"); File.Copy(Path.Combine(repository, "tests", "fixtures", "vector-curves.pdf"), vectorAi); var aiInput = ImageLoader.Load(vectorAi, 0);
            var aiSession = new WorkflowSession(aiInput.Image, aiInput.Vector); aiSession.ApplySize(211, 177); var aiPixels = new byte[vectorPixels.Length]; aiSession.Resized!.CopyPixels(aiPixels, 211 * 4, 0); Check(aiPixels.SequenceEqual(vectorPixels), "PDF-compatible AI uses same curve engine");
            const string svgMarkup = """
                <svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="32" height="24" viewBox="0 0 32 24">
                  <rect id="page-background" x="0" y="0" width="32" height="24" fill="#ffffff" />
                  <g inkscape:groupmode="layer" inkscape:label="Curves &amp; paths" data-layer="true">
                    <path id="curve" data-name="Bézier curve" d="M 3 20 C 6 2 24 2 29 20" fill="none" stroke="#102030" stroke-width="2" />
                    <circle id="dot" cx="16" cy="12" r="2" fill="rgba(240, 128, 16, 0.75)" />
                  </g>
                  <g inkscape:groupmode="layer" inkscape:label="Hidden layer" data-layer="true" display="none">
                    <path id="hidden" d="M 1 1 L 8 8" stroke="#ff0000" />
                  </g>
                </svg>
                """;
            var editableSvg = VectorDesignDocument.FromSvg(svgMarkup);
            Check(editableSvg.Width == 32 && editableSvg.Height == 24 && editableSvg.Layers.Count == 2 && editableSvg.Layers[0].Name == "Curves & paths" && !editableSvg.Layers[1].Visible, "SVG dimensions, Inkscape layer labels, and hidden-layer state import");
            var importedCurve = editableSvg.Layers[0].Objects.Single(item => item.Name == "Bézier curve").Paths.Single();
            Check(importedCurve.Nodes.Count == 2 && importedCurve.Nodes[0].CurveToNext && importedCurve.Nodes[0].HasOut && importedCurve.Nodes[1].HasIn, "SVG cubic Bézier anchors and control handles remain editable");
            var arcStart = new System.Windows.Point(10, 40); var arcEnd = new System.Windows.Point(90, 40); var arcControl = new System.Windows.Point(70, 60);
            var asymmetricArc = VectorDesignDocument.CreateCubicArc(arcStart, arcEnd, arcControl, symmetric: false);
            var symmetricArc = VectorDesignDocument.CreateCubicArc(arcStart, arcEnd, arcControl, symmetric: true);
            Check(asymmetricArc.Nodes.Count == 2 && asymmetricArc.Nodes[0].CurveToNext && asymmetricArc.Nodes[0].HasOut && asymmetricArc.Nodes[1].HasIn && Math.Abs(asymmetricArc.Nodes[0].OutX + asymmetricArc.Nodes[1].InX - 100) > 1, "three-step curve control creates an editable asymmetric cubic arc");
            Check(Math.Abs(symmetricArc.Nodes[0].OutX + symmetricArc.Nodes[1].InX - 100) < 1e-9 && Math.Abs(symmetricArc.Nodes[0].OutY - symmetricArc.Nodes[1].InY) < 1e-9, "Shift-constrained arc uses mirrored cubic handles");
            var convertedLine = new VectorDesignPath { Nodes = new() { VectorDesignDocument.Node(0, 0), VectorDesignDocument.Node(90, 45) } };
            Check(VectorDesignDocument.ConvertLineSegmentToBezier(convertedLine, 0) && convertedLine.Nodes[0].CurveToNext && convertedLine.Nodes[0].HasOut && convertedLine.Nodes[1].HasIn && Math.Abs(convertedLine.Nodes[0].OutX - 30) < 1e-9 && Math.Abs(convertedLine.Nodes[1].InX - 60) < 1e-9 && !VectorDesignDocument.ConvertLineSegmentToBezier(convertedLine, 0), "straight path segment converts once to a standard editable cubic Bézier");
            Check(VectorDesignDocument.ParseColor("#f08") == Color.FromRgb(255, 0, 136) && VectorDesignDocument.ParseColor("rgba(240,128,16,0.75)").A == 191, "SVG CSS short-hex and RGBA colors parse");
            const string stylePrecedenceSvg = """
                <svg xmlns="http://www.w3.org/2000/svg" width="16" height="16">
                  <g color="#0000ff" fill="#ff0000">
                    <rect x="1" y="1" width="14" height="14" fill="#ffff00" stroke="#ff0000" style="fill: currentColor; stroke: #00ff00" />
                  </g>
                </svg>
                """;
            var styledObject = VectorDesignDocument.FromSvg(stylePrecedenceSvg).Layers[0].Objects.Single();
            Check(VectorDesignDocument.ParseColor(styledObject.Fill) == Color.FromRgb(0, 0, 255) && VectorDesignDocument.ParseColor(styledObject.Stroke) == Color.FromRgb(0, 255, 0), "SVG style declarations override presentation attributes and inherit currentColor");
            const string roundedRectSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"32\" height=\"16\"><rect x=\"1\" y=\"1\" width=\"30\" height=\"14\" rx=\"3\" ry=\"3\" /></svg>";
            var roundedRect = VectorDesignDocument.FromSvg(roundedRectSvg).Layers[0].Objects.Single().Paths.Single();
            Check(roundedRect.Nodes.Count == 8 && !roundedRect.Nodes[0].CurveToNext && roundedRect.Nodes[1].CurveToNext && roundedRect.Nodes[7].CurveToNext, "rounded SVG rectangles preserve straight edges and curved corners");
            var roundTripSvg = VectorDesignDocument.FromSvg(editableSvg.ToSvg());
            Check(roundTripSvg.Layers.Count == 2 && roundTripSvg.Layers[0].Objects.Count == editableSvg.Layers[0].Objects.Count && !roundTripSvg.Layers[1].Visible, "SVG editable object and layer roundtrip");
            var studioDocument = new VectorDesignDocument(32, 24);
            studioDocument.Studio.BackgroundColor = "#F7F5F0"; studioDocument.Studio.RepeatMode = VectorRepeatMode.HalfDrop;
            studioDocument.Studio.FabricTexture = VectorFabricTexture.Twill; studioDocument.Studio.FabricOpacity = .22;
            studioDocument.Studio.ShowFrame = false; studioDocument.Studio.ShowGrid = true;
            studioDocument.Studio.SymmetryEnabled = true; studioDocument.Studio.SymmetrySegments = 6;
            studioDocument.Studio.SymmetryMode = VectorSymmetryMode.Rotate; studioDocument.Studio.ShowSymmetryGuides = false;
            studioDocument.CurrentLayer.Objects.Add(new VectorDesignObject { Name = "نشان", Fill = "#C9A58B", Stroke = "none", Paths = new List<VectorDesignPath> { VectorDesignDocument.RoundedRectanglePath(8, 6, 16, 12, 3) } });
            var studioRoundTrip = VectorDesignDocument.FromSvg(studioDocument.ToSvg());
            Check(studioRoundTrip.Studio.BackgroundColor == "#F7F5F0" && studioRoundTrip.Studio.RepeatMode == VectorRepeatMode.HalfDrop && studioRoundTrip.Studio.FabricTexture == VectorFabricTexture.Twill && Math.Abs(studioRoundTrip.Studio.FabricOpacity - .22) < 1e-8 && !studioRoundTrip.Studio.ShowFrame && studioRoundTrip.Studio.ShowGrid && studioRoundTrip.Studio.SymmetryEnabled && studioRoundTrip.Studio.SymmetrySegments == 6 && studioRoundTrip.Studio.SymmetryMode == VectorSymmetryMode.Rotate && !studioRoundTrip.Studio.ShowSymmetryGuides, "repeat, symmetry, background, and fabric settings survive an editable SVG roundtrip");
            var invalidStudio = studioDocument.Clone(); invalidStudio.Studio.FabricOpacity = 1.1;
            Expect<InvalidDataException>(() => invalidStudio.Validate());
            Check(VectorStudioAlgorithms.RepeatPreviewPlacements(VectorRepeatMode.HalfDrop).Count == 15 && VectorStudioAlgorithms.RepeatPreviewPlacements(VectorRepeatMode.Brick).Count == 15 && VectorStudioAlgorithms.RepeatPreviewPlacements(VectorRepeatMode.Mirror).Count == 9 && VectorStudioAlgorithms.RepeatPreviewPlacements(VectorRepeatMode.HalfDrop).Single(tile => tile.IsCenter).Column == 0 && VectorStudioAlgorithms.RepeatPreviewPlacements(VectorRepeatMode.HalfDrop).Single(tile => tile.Column == 1 && tile.Row == 0).Y == .5 && VectorStudioAlgorithms.RepeatPreviewPlacements(VectorRepeatMode.Brick).Single(tile => tile.Column == 0 && tile.Row == 1).X == .5, "centered repeat layouts include staggered bleed tiles and retain the editable center");
            var symmetrySource = new VectorDesignObject { Name = "نقطه", Fill = "none", Stroke = "#000000", Paths = new List<VectorDesignPath> { new() { Nodes = new List<VectorDesignNode> { VectorDesignDocument.Node(22, 12) } } } };
            var mirrorCopies = VectorStudioAlgorithms.CreateSymmetryCopies(symmetrySource, 32, 24, 4, VectorSymmetryMode.Mirror);
            Check(mirrorCopies.Count == 4 && mirrorCopies.Select(item => item.Id).Distinct().Count() == 4 && mirrorCopies[0].Id == symmetrySource.Id && Math.Abs(mirrorCopies[1].Paths[0].Nodes[0].X - 16) < 1e-8 && Math.Abs(mirrorCopies[1].Paths[0].Nodes[0].Y - 6) < 1e-8 && Math.Abs(mirrorCopies[2].Paths[0].Nodes[0].X - 10) < 1e-8, "radial mirror symmetry produces unique, correctly reflected editable copies");
            var leafStamp = VectorStudioAlgorithms.CreateStampPath("leaf", new System.Windows.Point(20, 20), 1.5);
            var spiralStamp = VectorStudioAlgorithms.CreateSpiral(new System.Windows.Point(20, 20), new System.Windows.Point(25, 20), 3);
            Check(leafStamp.Closed && leafStamp.Nodes.Count == 2 && Math.Abs(leafStamp.Nodes[0].Y - -34) < 1e-8 && spiralStamp.Paths.Single().Nodes.Count == 73 && Math.Abs(spiralStamp.Paths.Single().Nodes[^1].X - 25) < 1e-8, "fabric motif stamps and editable spiral paths honor their geometry settings");
            Check(VectorStudioAlgorithms.Colorways.Count >= 4 && VectorStudioAlgorithms.Colorways.All(colorway => colorway.Palette.Count >= 3), "built-in fabric colorways provide distinct multi-color palettes");
            var repeatRaster = VectorStudioRenderer.Render(studioDocument, repeatedPattern: true, scale: 1, includeFabric: false);
            Check(repeatRaster.PixelWidth == 96 && repeatRaster.PixelHeight == 72, "half-drop print renderer emits a bounded 3×3 repeat raster");
            string printSvg = VectorStudioSvgExport.Build(studioDocument, repeatedPattern: true, includeFabric: true);
            var printRoot = System.Xml.Linq.XDocument.Parse(printSvg).Root!;
            Check((string?)printRoot.Attribute("data-export-scope") == "pattern-3x3" && (string?)printRoot.Attribute("width") == "96px" && printRoot.Descendants().Count(element => element.Name.LocalName == "use") >= 15, "repeat SVG export keeps the tile metadata and emits the staggered print layout");
            var separatedDocument = new VectorDesignDocument(16, 8); separatedDocument.Studio.BackgroundColor = "#FFFFFF";
            separatedDocument.CurrentLayer.Objects.Add(new VectorDesignObject { Name = "قرمز", Fill = "#FF0000", Stroke = "none", Paths = new List<VectorDesignPath> { VectorDesignDocument.RoundedRectanglePath(1, 1, 6, 6, 0) } });
            separatedDocument.CurrentLayer.Objects.Add(new VectorDesignObject { Name = "آبی", Fill = "#0000FF", Stroke = "none", Paths = new List<VectorDesignPath> { VectorDesignDocument.RoundedRectanglePath(9, 1, 6, 6, 0) } });
            var redSeparation = VectorStudioRenderer.Render(separatedDocument, isolatedColor: "#FF0000");
            var separationPixels = new byte[16 * 8 * 4]; redSeparation.CopyPixels(separationPixels, 16 * 4, 0);
            Check(separationPixels[(3 * 16 + 3) * 4 + 2] == 255 && separationPixels[(3 * 16 + 11) * 4 + 2] == 255 && separationPixels[(3 * 16 + 11) * 4] == 255, "isolated print channel keeps the selected color and replaces other channels with the page ground");
            var svgRaster = editableSvg.Render(64, 48);
            Check(svgRaster.PixelWidth == 64 && svgRaster.PixelHeight == 48, "SVG vector renderer supports explicit output dimensions");
            const string crispSvg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"8\" height=\"8\"><rect x=\"2\" y=\"1\" width=\"3\" height=\"5\" fill=\"#000000\" stroke=\"none\"/></svg>";
            var crispPixels = new byte[8 * 8 * 4]; VectorDesignDocument.FromSvg(crispSvg).Render().CopyPixels(crispPixels, 8 * 4, 0);
            Check(Enumerable.Range(0, 8 * 8).All(i => crispPixels[i * 4 + 3] == 255 && (crispPixels[i * 4] is 0 or 255) && (crispPixels[i * 4 + 1] is 0 or 255) && (crispPixels[i * 4 + 2] is 0 or 255)), "vector-to-pixel transfer disables antialiasing and emits crisp hard-edge pixels");
            var freehandSamples = Enumerable.Range(0, 241).Select(i => new System.Windows.Point(i, 64 + 14 * Math.Sin(i * Math.PI * 4 / 240) + 1.25 * Math.Sin(i * .81))).ToArray();
            var fittedPath = BezierCurveFitter.Fit(freehandSamples, 1.5);
            var tightFit = BezierCurveFitter.Fit(freehandSamples, .75);
            var looseFit = BezierCurveFitter.Fit(freehandSamples, 4);
            bool editableCubics = fittedPath.Nodes.Count >= 2 && fittedPath.Nodes[0].X == freehandSamples[0].X && fittedPath.Nodes[^1].X == freehandSamples[^1].X;
            for (int i = 0; i < fittedPath.Nodes.Count - 1; i++) editableCubics &= fittedPath.Nodes[i].CurveToNext && fittedPath.Nodes[i].HasOut && fittedPath.Nodes[i + 1].HasIn;
            double maximumFitError = freehandSamples.Max(sample => DistanceToFittedPath(fittedPath, sample));
            Check(fittedPath.Nodes.Count < freehandSamples.Length / 3 && tightFit.Nodes.Count >= looseFit.Nodes.Count && editableCubics && maximumFitError <= 2.1, "Schneider/Paper.js curve fitting reduces a wavy freehand line to editable Bézier anchors within tolerance");
            var fittedDocument = new VectorDesignDocument(256, 128);
            fittedDocument.CurrentLayer.Objects.Add(new VectorDesignObject { Name = "هموارشده", Fill = "none", Stroke = "#000000", StrokeWidth = 2, Paths = new List<VectorDesignPath> { fittedPath } });
            fittedDocument.Validate();
            var fittedRoundTrip = VectorDesignDocument.FromSvg(fittedDocument.ToSvg()).Layers[0].Objects.Single().Paths.Single();
            Check(fittedRoundTrip.Nodes.Count == fittedPath.Nodes.Count && fittedRoundTrip.Nodes.Take(fittedRoundTrip.Nodes.Count - 1).All(node => node.CurveToNext && node.HasOut), "smart-smooth result remains editable after SVG save/reopen");
            string svgPath = Path.Combine(dir, "editable.svg"); File.WriteAllText(svgPath, svgMarkup, System.Text.Encoding.UTF8);
            var svgInput = ImageLoader.Load(svgPath, 0);
            Check(svgInput.Format == "SVG" && svgInput.PageCount == 1 && svgInput.Vector?.IsSvg == true, "SVG is a vector-preserving image source");
            Expect<ArgumentOutOfRangeException>(() => ImageLoader.Load(svgPath, 1));
            var svgSession = new WorkflowSession(svgInput.Image, svgInput.Vector); svgSession.ApplySize(64, 48);
            string svgProject = Path.Combine(dir, "svg-source.sam");
            ProjectFile.Save(svgProject, new ProjectState(svgSession, "editable.svg", "64", "48", "256", "Size", false, 0, Array.Empty<string?>()), Array.Empty<string>());
            var reopenedSvgSession = ProjectFile.Load(svgProject).Session; reopenedSvgSession.ApplySize(64, 48);
            var svgPixels = new byte[64 * 48 * 4]; var reopenedSvgPixels = new byte[svgPixels.Length]; svgSession.Resized!.CopyPixels(svgPixels, 64 * 4, 0); reopenedSvgSession.Resized!.CopyPixels(reopenedSvgPixels, 64 * 4, 0);
            Check(reopenedSvgSession.Vector?.IsSvg == true && reopenedSvgSession.Vector.SvgMarkup == svgMarkup && svgPixels.SequenceEqual(reopenedSvgPixels), "SAM v14 embeds SVG source and deterministically rerenders it after reopen");
            var vectorGraph = new ModuleGraph();
            var vectorSourceNode = vectorGraph.Add(ModuleKind.VectorLoad, 0, 0); vectorSourceNode.ImagePng = ModuleExecutor.EmbedImage(svgInput.Image); vectorSourceNode.VectorSvgBase64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svgMarkup));
            var vectorResizeNode = vectorGraph.Add(ModuleKind.Resize, 150, 0); vectorResizeNode.Width = 64; vectorResizeNode.Height = 48; vectorGraph.Connect(vectorSourceNode.Id, vectorResizeNode.Id, "image");
            var vectorDesignNode = vectorGraph.Add(ModuleKind.VectorDesign, 300, 0); vectorDesignNode.VectorSvgBase64 = vectorSourceNode.VectorSvgBase64; vectorDesignNode.Configured = true;
            var graphValues = ModuleExecutor.Run(vectorGraph, vectorResizeNode.Id);
            Check(graphValues[vectorResizeNode.Id].Image is { PixelWidth: 64, PixelHeight: 48 } && graphValues[vectorResizeNode.Id].Vector?.IsSvg == true, "vector-load graph nodes retain SVG for downstream vector resizing");
            var designValues = ModuleExecutor.Run(vectorGraph, vectorDesignNode.Id);
            Check(designValues[vectorDesignNode.Id].Image is { PixelWidth: 32, PixelHeight: 24 } && designValues[vectorDesignNode.Id].Vector?.IsSvg == true, "vector-design graph node emits a rendered image and editable SVG source");
            string vectorGraphPath = Path.Combine(dir, "vector-graph.sam"); ModuleProjectFile.Save(vectorGraphPath, vectorGraph);
            var reopenedVectorGraph = ModuleProjectFile.Load(vectorGraphPath); var restoredDesignNode = reopenedVectorGraph.Nodes.Single(item => item.Kind == ModuleKind.VectorDesign);
            Check(ModuleExecutor.Run(reopenedVectorGraph, restoredDesignNode.Id)[restoredDesignNode.Id].Vector?.SvgMarkup == svgMarkup, "graph project preserves its editable SVG module");
            string zipped = Path.Combine(repository, "tests", "fixtures", "designscope-reference.zip");
            using (var archive = ZipFile.OpenRead(zipped))
            {
                foreach (string file in new[] { "baft.bmp", "orgin1.bmp", "machin.jc5", "machin.jc6", "legacy-design.jc5", "designscope-view-of-legacy.bmp" })
                {
                    var item = archive.GetEntry(file) ?? throw new Exception("Missing DesignScope reference: " + file);
                    using var input = item.Open(); using var outputFile = File.Create(Path.Combine(dir, file)); input.CopyTo(outputFile);
                }
            }
            var referenceMap = ImageLoader.Load(Path.Combine(dir, "baft.bmp"), 0).Image;
            Expect<InvalidDataException>(() => Jc5Codec.Encode(referenceMap, "test.jc5"));
            byte[] generated = Jc5Codec.Encode(referenceMap, "test.jc5", true);
            Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(dir, "machin.jc5")))).Equals("A378D4FA18D1641BBB7453AC3BE8B35D4D1B1CCB0FE7F5BFA97E5392693E04C7"), "Bonas user sample is the same JC5 fixture, independently identified");
            var refBytes = new byte[1200 * 1200 * 4];
            new FormatConvertedBitmap(referenceMap, PixelFormats.Bgra32, null, 0).CopyPixels(refBytes, 1200 * 4, 0);
            foreach (string file in new[] { "machin.jc5", "machin.jc6" })
            {
                byte[] reference = File.ReadAllBytes(Path.Combine(dir, file));
                Check(reference.AsSpan(reference.Length - 180000).SequenceEqual(generated.AsSpan(generated.Length - 180000)), "DesignScope exact machine raster for " + file);
                var hookMap = Jc5Codec.Decode(reference); var grayMap = new byte[1200 * 1200]; hookMap.CopyPixels(grayMap, 1200, 0);
                for (int i = 0; i < grayMap.Length; i++)
                    Check(grayMap[i] == (refBytes[i * 4 + 1] == 0 ? 0 : 255), "DesignScope exact decoded hook pixel");
            }
            // Actual old application output: normal interpretation shows DesignScope's distorted view;
            // explicit legacy interpretation restores the original full hook map.
            byte[] oldJc = File.ReadAllBytes(Path.Combine(dir, "legacy-design.jc5"));
            var oldView = Jc5Codec.Decode(oldJc); var correctedOldView = Jc5Codec.Decode(oldJc, true);
            byte[] oldGray = new byte[1200 * 1200], correctedGray = new byte[1200 * 1200];
            oldView.CopyPixels(oldGray, 1200, 0); correctedOldView.CopyPixels(correctedGray, 1200, 0);
            var seen = ImageLoader.Load(Path.Combine(dir, "designscope-view-of-legacy.bmp"), 0).Image;
            byte[] seenPixels = new byte[1200 * 1200 * 4];
            new FormatConvertedBitmap(seen, PixelFormats.Bgra32, null, 0).CopyPixels(seenPixels, 1200 * 4, 0);
            for (int i = 0; i < oldGray.Length; i++)
            {
                Check(oldGray[i] == (seenPixels[i * 4 + 1] == 0 ? 0 : 255), "legacy JC5 reproduces DesignScope view");
                Check(correctedGray[i] == (refBytes[i * 4 + 1] == 0 ? 0 : 255), "legacy JC5 restores original reference map");
            }
            // Five supplied pattern grids and their phase reproduce the independently supplied woven image.
            var colorful = ImageLoader.Load(Path.Combine(dir, "orgin1.bmp"), 0).Image;
            var wovenSession = new WorkflowSession(colorful); wovenSession.ApplySize(1200, 1200); wovenSession.ApplyColors(50);
            var referencePatterns = new Dictionary<int, int> { [0x656067] = 0, [0xE44944] = 1, [0xB9A771] = 2, [0xF7951D] = 3, [0xFFFFFF] = 4 };
            Check(wovenSession.Palette!.Colors.Length == 5, "reference palette count");
            for (int i = 0; i < wovenSession.Palette.Colors.Length; i++)
                wovenSession.AssignPattern(i, PatternLibrary.Presets[referencePatterns[wovenSession.Palette.Colors[i]]].Pattern);
            byte[] woven = new byte[1200 * 1200 * 4]; wovenSession.PatternPreview!.CopyPixels(woven, 1200 * 4, 0);
            for (int i = 0; i < 1200 * 1200; i++)
                Check(woven[i * 4] == (refBytes[i * 4 + 1] == 0 ? 0 : 255), "reference pattern placement and phase");
            // Manual edits preserve every pixel, target color, remaining patterns, and SAM state.
            var profilePath=System.IO.Path.Combine(dir,"test-machine.samm");
            var profileSetup=new MachineSetup(AbsoluteLayout:true,TotalHooks:"30",DesignStart:"4",WeftStart:"1");
            MachineProfile.Save(profilePath,profileSetup,"Bonas"); var loadedProfile=MachineProfile.Load(profilePath);
            Check(loadedProfile.Manufacturer=="Bonas" && loadedProfile.Setup.TotalHooks=="30" && loadedProfile.Setup.DesignStart=="4", "independent machine profile roundtrip");
            Expect<ArgumentException>(()=>MachineProfile.Validate(profileSetup with { DesignStart="30" },"Bonas"));
            Check(AiDesignAdvisor.ValidateBaseUrl(AiDesignAdvisor.DefaultBaseUrl).AbsolutePath=="/v1","FCC advisor defaults to its documented local v1 API");
            Check(AiDesignAdvisor.ValidateBaseUrl("http://localhost:8082/v1").IsLoopback && AiDesignAdvisor.ValidateBaseUrl("http://127.0.0.1:8082/v1/models").AbsolutePath=="/v1","FCC accepts loopback addresses and normalizes a pasted /models endpoint to its base API path");
            Expect<ArgumentException>(()=>AiDesignAdvisor.ValidateBaseUrl("http://provider.example/v1"));
            Expect<ArgumentException>(()=>AiDesignAdvisor.ValidateBaseUrl("https://provider.example/v1"));
            Expect<ArgumentException>(()=>AiDesignAdvisor.ValidateBaseUrl("https://user@provider.example/v1"));
            var oldAiPreferences=JsonSerializer.Deserialize<UserPreferences>("{\"AiImageEndpoint\":\"https://obsolete.invalid/v1/images\",\"AiImageModel\":\"legacy-image-model\"}")!;
            Check(oldAiPreferences.AiAdvisorEndpoint==AiDesignAdvisor.DefaultBaseUrl && !typeof(UserPreferences).GetProperties().Any(property=>property.Name is "AiImageEndpoint" or "AiImageModel"),"legacy image-provider preferences are ignored and the FCC-only preferences have no image-provider settings");
            var advisorHandler=new FakeAiAdvisorHandler();
            using(var advisorClient=new System.Net.Http.HttpClient(advisorHandler))
            {
                var models=AiDesignAdvisor.ListModelsAsync(AiDesignAdvisor.DefaultBaseUrl,"local-test-key",advisorClient).GetAwaiter().GetResult();
                Check(models.SequenceEqual(new[]{"local/vision-model","local/text-model"}) && advisorHandler.LastRequestUri?.AbsolutePath=="/v1/models","FCC model discovery uses its local models endpoint");
                var advice=AiDesignAdvisor.SuggestAsync(b.Image,"local/vision-model",AiDesignAdvisor.DefaultBaseUrl,"local-test-key",advisorClient).GetAwaiter().GetResult();
                Check(advice.Contains("پیشنهاد",StringComparison.Ordinal) && advisorHandler.LastRequestUri?.AbsolutePath=="/v1/chat/completions" && advisorHandler.LastAuthorization=="Bearer local-test-key" && advisorHandler.LastBody?.Contains("data:image/png;base64,",StringComparison.Ordinal)==true && advisorHandler.LastBody.Contains("local/vision-model",StringComparison.Ordinal),"FCC advisor sends a bounded image prompt using its local chat-completions endpoint");
                const string textPrompt="فقط از روی متن، سه نکتهٔ کوتاه برای انتخاب رنگ تار و پود پیشنهاد بده.";
                var textAdvice=AiDesignAdvisor.SuggestAsync(null,textPrompt,"local/text-model",AiDesignAdvisor.DefaultBaseUrl,"local-test-key",advisorClient).GetAwaiter().GetResult();
                using var textRequest=JsonDocument.Parse(advisorHandler.LastBody!);
                var textContent=textRequest.RootElement.GetProperty("messages")[1].GetProperty("content");
                Check(textAdvice.Contains("پیشنهاد",StringComparison.Ordinal) && textContent.ValueKind==JsonValueKind.String && textContent.GetString()==textPrompt && !advisorHandler.LastBody.Contains("image_url",StringComparison.Ordinal) && !advisorHandler.LastBody.Contains("data:image",StringComparison.Ordinal) && advisorHandler.LastBody.Contains("local/text-model",StringComparison.Ordinal),"FCC accepts a custom prompt as text-only content without encoding or requiring an image");
                Check(AiDesignAdvisor.PromptFingerprint(textPrompt).Length==64 && AiDesignAdvisor.PromptFingerprint(textPrompt)!=AiDesignAdvisor.PromptFingerprint(textPrompt+" تغییر"),"FCC prompt fingerprints are stable SHA-256 values and distinguish edits");
            }
            var fccErrorHandler=new FakeAiAdvisorHandler {FailureStatusCode=System.Net.HttpStatusCode.Unauthorized,FailureBody="{\"error\":{\"message\":\"invalid_api_key\"}}"};
            using(var fccErrorClient=new System.Net.Http.HttpClient(fccErrorHandler))
            {
                string failure="";try{_=AiDesignAdvisor.ListModelsAsync(AiDesignAdvisor.DefaultBaseUrl,"bad-key",fccErrorClient).GetAwaiter().GetResult();}catch(InvalidOperationException ex){failure=ex.Message;}
                Check(failure.Contains("HTTP 401",StringComparison.Ordinal) && failure.Contains("invalid_api_key",StringComparison.Ordinal),"FCC connection diagnostics preserve the HTTP status and bounded provider error details");
            }
            var advisorGraph=new ModuleGraph();var advisorSource=advisorGraph.Add(ModuleKind.Load,0,0);advisorSource.ImagePng=ModuleExecutor.EmbedImage(b.Image);
            var advisorNode=advisorGraph.Add(ModuleKind.AiAdvisor,310,0);advisorNode.AiAdvice="پیشنهاد نمونه برای بازبینی";advisorNode.AiAdviceInputHash=ModuleExecutor.ImageFingerprint(b.Image);
            var advisorReport=advisorGraph.Add(ModuleKind.Report,620,0);advisorGraph.Connect(advisorSource.Id,advisorNode.Id,"image");advisorGraph.Connect(advisorNode.Id,advisorReport.Id,"report");
            var advisorResult=ModuleExecutor.Run(advisorGraph,advisorReport.Id)[advisorReport.Id];
            Check(advisorResult.ReportItems?.Single().Value.DesignFields?.Single().Text=="پیشنهاد نمونه برای بازبینی" && advisorResult.ReportItems.Single().Value.QualityNotes?.Single().Contains("خروجی ماشین")==true,"legacy image-based FCC advice remains reportable as non-machine metadata");
            advisorNode.AiPrompt="پرامپت تازه برای پیشنهاد قدیمی";Expect<InvalidOperationException>(()=>ModuleExecutor.Run(advisorGraph,advisorReport.Id));advisorNode.AiPrompt="";
            advisorNode.AiAdviceInputHash=new string('0',64);Expect<InvalidOperationException>(()=>ModuleExecutor.Run(advisorGraph,advisorReport.Id));
            const string storedTextPrompt="پیشنهاد را فقط بر اساس توضیح متنی من بنویس.";
            var textAdvisorGraph=new ModuleGraph();var textAdvisorNode=textAdvisorGraph.Add(ModuleKind.AiAdvisor,0,0);textAdvisorNode.AiPrompt=storedTextPrompt;textAdvisorNode.AiAdvice="سه نکتهٔ رنگی برای بازبینی.";textAdvisorNode.AiAdvicePromptHash=AiDesignAdvisor.PromptFingerprint(storedTextPrompt);
            var textAdvisorReport=textAdvisorGraph.Add(ModuleKind.Report,310,0);textAdvisorGraph.Connect(textAdvisorNode.Id,textAdvisorReport.Id,"report");
            var textAdvisorResult=ModuleExecutor.Run(textAdvisorGraph,textAdvisorReport.Id)[textAdvisorReport.Id];
            var textAdviceFields=textAdvisorResult.ReportItems?.Single().Value.DesignFields?.Select(field=>field.Text).ToArray();
            Check(textAdvisorNode.AiAdviceInputHash is null && textAdviceFields?.SequenceEqual(new[]{storedTextPrompt,"سه نکتهٔ رنگی برای بازبینی."})==true,"prompt-only FCC advice is valid without an image and its prompt is included in the report");
            textAdvisorNode.AiPrompt+=" تغییر";Expect<InvalidOperationException>(()=>ModuleExecutor.Run(textAdvisorGraph,textAdvisorReport.Id));
            var safeMap=MachineComposer.Compose(b.Image,new MachineSetup(LeftWidth:"1",RightWidth:"1",LeftPattern:new WeavePattern(1,1,new byte[]{0}),RightPattern:new WeavePattern(1,1,new byte[]{255}),AbsoluteLayout:true,TotalHooks:"9",DesignStart:"3"));
            var safeInput=new ModuleValue(ModuleData.Fabric,safeMap.Image,Composition:safeMap); var safeFabric=CompositionView.Fabric(safeMap);
            var sameEdited=ModuleExecutor.ApplyFloatEdit(safeInput,ModuleExecutor.EmbedImage(safeFabric));
            Check(DesignAnalysis.ReadBinary(sameEdited.Image!).SequenceEqual(DesignAnalysis.ReadBinary(safeMap.Image)), "float edits preserve signal and outside-fabric columns");
            var forbidden=DesignAnalysis.ReadBinary(safeFabric); forbidden[0]=forbidden[0]==0?(byte)255:(byte)0;
            var forbiddenImage=BitmapSource.Create(safeFabric.PixelWidth,safeFabric.PixelHeight,96,96,PixelFormats.Gray8,null,forbidden,safeFabric.PixelWidth); forbiddenImage.Freeze();
            Expect<InvalidDataException>(()=>ModuleExecutor.ApplyFloatEdit(safeInput,ModuleExecutor.EmbedImage(forbiddenImage)));
            var autoPair=AutoWeaveAssignments.Pair(new[]{11,22,33},3,new[]{2,0,1},new[]{2,0},new Dictionary<int,int>());
            Check(autoPair.Count==2 && autoPair[11]==0 && autoPair[22]==2 && !autoPair.ContainsKey(33), "automatic weaves pair selected items in visual order and leave remaining colors unassigned");
            Expect<ArgumentOutOfRangeException>(()=>AutoWeaveAssignments.Pair(new[]{1},1,new[]{2},new[]{0},new Dictionary<int,int>()));
            var encryptedData=EncryptedProject.Encrypt(System.Text.Encoding.UTF8.GetBytes("private sample"),"user pass 123");
            Check(System.Text.Encoding.UTF8.GetString(EncryptedProject.Decrypt(encryptedData,"user pass 123"))=="private sample", "encrypted project password roundtrip");
            Check(System.Text.Encoding.UTF8.GetString(EncryptedProject.Decrypt(encryptedData,"Mir@1354@sam"))=="private sample", "explicitly requested shared recovery password roundtrip");
            Expect<InvalidDataException>(()=>EncryptedProject.Decrypt(encryptedData,"incorrect")); var tampered=(byte[])encryptedData.Clone(); tampered[^1]^=1; Expect<InvalidDataException>(()=>EncryptedProject.Decrypt(tampered,"user pass 123")); Expect<InvalidDataException>(()=>EncryptedProject.Decrypt(tampered,"Mir@1354@sam")); var headerTampered=(byte[])encryptedData.Clone();headerTampered[25]^=1;Expect<InvalidDataException>(()=>EncryptedProject.Decrypt(headerTampered,"user pass 123"));
            var localPrefs=new UserPreferences(); Check(localPrefs.Theme==ThemeManager.ThemeId && ThemeManager.AvailableThemes.Select(theme=>theme.Id).SequenceEqual(new[]{"jacquard","dark","light","calm","ocean"}) && localPrefs.AiAdvisorEndpoint==AiDesignAdvisor.DefaultBaseUrl, "new preferences default to Vazir, retain four selectable palettes, and use local FCC"); localPrefs.SetPassword("local pass 123"); Check(localPrefs.Verify("local pass 123") && !localPrefs.Verify("wrong"), "local startup password uses a salted verifier");
            var checkedBinary=GraphChecks.Threshold(b.Image,128,false); Check(DesignAnalysis.ReadBinary(checkedBinary).SequenceEqual(pixels), "threshold conversion preserves binary input");
            var flippedBinary=GraphChecks.Threshold(b.Image,128,true); Check(DesignAnalysis.ReadBinary(flippedBinary).SequenceEqual(pixels.Select(x=>(byte)(255-x))), "threshold conversion supports inversion");
            var imageDiff=GraphChecks.Compare(checkedBinary,flippedBinary); Check(imageDiff.changed==pixels.Length, "comparison counts changed pixels");
            Expect<ArgumentException>(()=>GraphChecks.Compare(checkedBinary,BitmapSource.Create(1,1,96,96,PixelFormats.Gray8,null,new byte[]{0},1)));
            var seam=GraphChecks.Seams(b.Image); Check(seam.horizontal==2 && seam.vertical==3, "repeat boundary comparison counts mismatched edge pixels");
            var cyclic=PeriodicFloatAnalysis.Analyze(new byte[]{0,0,255,255,0},5,1,2,FloatDirection.Weft);
            Check(cyclic.BlackRuns==1 && cyclic.WhiteRuns==1 && cyclic.CrossingRuns==1 && cyclic.LongestFinite==3 && cyclic.UnboundedBlack==0,"direct repeat joins boundary float once");
            var verticalCyclic=PeriodicFloatAnalysis.Analyze(new byte[]{0,0,255,255,0},1,5,4,FloatDirection.Warp);
            Check(verticalCyclic.BlackRuns==0 && verticalCyclic.WhiteRuns==0 && verticalCyclic.LongestFinite==3,"periodic threshold is inclusive and independent of direction");
            var infinite=PeriodicFloatAnalysis.Analyze(new byte[]{0,0,0,255,255,255},3,2,100,FloatDirection.Weft);
            Check(infinite.UnboundedBlack==1 && infinite.UnboundedWhite==1 && infinite.LongestFinite==0,"solid repeated lines are unbounded even above one period");
            Expect<ArgumentException>(()=>PeriodicFloatAnalysis.Analyze(new byte[]{0,1},2,1,1,FloatDirection.Weft));
            // Compare the cyclic analysis with an independently merged linear-run oracle for every short binary line.
            for(int len=1;len<=8;len++) for(int bits=0;bits<(1<<len);bits++) for(int minimum=1;minimum<=len+1;minimum++)
            {
                var line=Enumerable.Range(0,len).Select(j=>(bits & (1<<j))==0?(byte)0:(byte)255).ToArray();
                var referenceRuns=DesignAnalysis.FindFloats(line,len,1,1,FloatDirection.Weft); bool uniform=referenceRuns.Count==1;
                int ub=uniform && line[0]==0?1:0, uw=uniform && line[0]==255?1:0; var segments=new List<(int size,bool black,bool crossing)>();
                if(!uniform)
                {
                    bool joins=line[0]==line[^1]; if(joins)segments.Add((referenceRuns[0].Length+referenceRuns[^1].Length,line[0]==0,true));
                    for(int k=joins?1:0;k<referenceRuns.Count-(joins?1:0);k++)segments.Add((referenceRuns[k].Length,referenceRuns[k].Black,false));
                }
                var periodicActual=PeriodicFloatAnalysis.Analyze(line,len,1,minimum,FloatDirection.Weft);
                Check(periodicActual.BlackRuns==segments.Count(t=>t.black && t.size>=minimum) && periodicActual.WhiteRuns==segments.Count(t=>!t.black && t.size>=minimum) && periodicActual.CrossingRuns==segments.Count(t=>t.crossing && t.size>=minimum) && periodicActual.UnboundedBlack==ub && periodicActual.UnboundedWhite==uw && periodicActual.LongestFinite==segments.Select(t=>t.size).DefaultIfEmpty(0).Max(),"periodic float exhaustive oracle");
            }
            var matchSource=new PaletteResult(4,1,4,new[]{0x000000,0x100000,0xff0000,0x800000},new byte[]{0,1,2,3},new[]{1,1,1,1});
            var matchReference=new PaletteResult(2,1,2,new[]{0x000000,0xff0000},new byte[]{0,1},new[]{1,1});
            var matched=PaletteReferenceMatcher.Match(matchSource,matchReference);
            Check(matched.Colors.SequenceEqual(new[]{0x000000,0xff0000}) && matched.Indices.SequenceEqual(new byte[]{0,0,1,1}) && matched.Counts.SequenceEqual(new[]{2,2}) && matchSource.Colors.Length==4,"reference palette matching merges nearest targets and keeps source immutable");
            var tiedSource=new PaletteResult(1,1,1,new[]{0x010000},new byte[]{0},new[]{1});var tiedReference=new PaletteResult(2,1,2,new[]{0x020000,0x000000},new byte[]{0,1},new[]{1,1});
            Check(PaletteReferenceMatcher.Match(tiedSource,tiedReference).Colors.Single()==0x020000,"palette match ties use first reference entry");
            Expect<ArgumentException>(()=>PaletteReferenceMatcher.Match(matchSource,matchReference with {Counts=new[]{0,0}}));
            var rectMask=GraphMasks.Rectangle(b.Image,1,0,1,2);Check(DesignAnalysis.ReadBinary(rectMask).SequenceEqual(new byte[]{0,255,0,0,255,0}),"rectangular mask selects exact zero-based pixels");
            var masked=GraphMasks.Apply(b.Image,rectMask,false,"#112233");var maskedBytes=new byte[24];masked.CopyPixels(maskedBytes,12,0);Check(maskedBytes[0]==0x33 && maskedBytes[1]==0x22 && maskedBytes[2]==0x11 && maskedBytes[4]==255 && maskedBytes[16]==0,"mask preserves selected pixels and fills outside only");
            var inverseMask=GraphMasks.Apply(b.Image,rectMask,true,"#112233");inverseMask.CopyPixels(maskedBytes,12,0);Check(maskedBytes[0]==0 && maskedBytes[4]==0x33 && maskedBytes[16]==0x33,"mask can preserve the complement");
            Expect<ArgumentException>(()=>GraphMasks.Rectangle(b.Image,2,0,2,1));Expect<ArgumentException>(()=>GraphMasks.Apply(b.Image,BitmapSource.Create(1,1,96,96,PixelFormats.Gray8,null,new byte[]{255},1),false,"#FFFFFF"));
            Check(DesignAnalysis.ReadBinary(b.Image).SequenceEqual(pixels),"mask operations never mutate source image");
            var qualityGraph=new ModuleGraph(); var binarySource=qualityGraph.Add(ModuleKind.BinaryLoad,0,0);binarySource.ImagePng=ModuleExecutor.EmbedImage(b.Image);var qc=qualityGraph.Add(ModuleKind.QualityCheck,250,0);qualityGraph.Connect(binarySource.Id,qc.Id,"fabric");
            Check(ModuleExecutor.Run(qualityGraph,qc.Id)[qc.Id].QualityNotes!.Any(t=>t.Contains("تعریف ماشین وصل نیست")), "quality module checks binary map without implying machine validation");
            var comparisonNode=qualityGraph.Add(ModuleKind.Compare,500,0); qualityGraph.Connect(binarySource.Id,comparisonNode.Id,"first");qualityGraph.Connect(qc.Id,comparisonNode.Id,"second");Check(ModuleExecutor.Run(qualityGraph,comparisonNode.Id)[comparisonNode.Id].QualityNotes![0].Contains("0"), "visual ports compare two fabric branches");
            var seamNode=qualityGraph.Add(ModuleKind.SeamCheck,750,0);qualityGraph.Connect(binarySource.Id,seamNode.Id,"image");Check(ModuleExecutor.Run(qualityGraph,seamNode.Id)[seamNode.Id].QualityNotes!.Count==3,"seam check accepts a binary map");
            var periodicNode=qualityGraph.Add(ModuleKind.PeriodicFloats,850,0);periodicNode.FloatWarp=false;periodicNode.FloatMinimum=2;qualityGraph.Connect(binarySource.Id,periodicNode.Id,"fabric");var periodicOutput=ModuleExecutor.Run(qualityGraph,periodicNode.Id)[periodicNode.Id];Check(DesignAnalysis.ReadBinary(periodicOutput.Image!).SequenceEqual(pixels) && periodicOutput.QualityNotes!.Count==6,"periodic float module reports without mutating map");
            var periodicReport=qualityGraph.Add(ModuleKind.Report,900,100);qualityGraph.Connect(periodicNode.Id,periodicReport.Id,"report");Check(ModuleExecutor.Run(qualityGraph,periodicReport.Id)[periodicReport.Id].ReportItems!.Single().Details.Contains("نامحدود"),"periodic findings appear in connected report");
            string periodicPath=Path.Combine(dir,"periodic.sam");ModuleProjectFile.SaveEncrypted(periodicPath,qualityGraph,"user pass 123");var periodicReload=ModuleProjectFile.LoadEncrypted(periodicPath,"user pass 123");Check(ModuleExecutor.Run(periodicReload,periodicNode.Id)[periodicNode.Id].QualityNotes!.SequenceEqual(periodicOutput.QualityNotes!),"periodic module configuration survives encrypted project roundtrip");
            var exportNode=qualityGraph.Add(ModuleKind.ExportData,1000,0);qualityGraph.Connect(binarySource.Id,exportNode.Id,"image");var exportValue=ModuleExecutor.Run(qualityGraph,exportNode.Id)[exportNode.Id];
            string exportPng=Path.Combine(dir,"graph-export.png");GraphExports.SaveImage(exportValue.Image!,exportPng,Array.Empty<string>());Check(ImageLoader.Load(exportPng,0).Image.PixelWidth==3,"graph image export writes PNG");
            string csv=Path.Combine(dir,"graph-palette.csv");GraphExports.SavePalette(pipeline.Palette!,csv,Array.Empty<string>());Check(File.ReadAllLines(csv).Length==3 && File.ReadAllText(csv).Contains("#000000"),"palette table CSV has header and color rows");Expect<IOException>(()=>GraphExports.SavePalette(pipeline.Palette!,csv,new[]{csv}));
            var graph = new ModuleGraph(); var graphLoad = graph.Add(ModuleKind.Load, 0, 0); graphLoad.ImagePng = ModuleExecutor.EmbedImage(b.Image);
            string secretGraph=Path.Combine(dir,"encrypted.sam"); ModuleProjectFile.SaveEncrypted(secretGraph,graph,"user pass 123"); Check(ModuleProjectFile.IsGraph(secretGraph) && ModuleProjectFile.IsEncrypted(secretGraph) && ModuleProjectFile.LoadEncrypted(secretGraph,"user pass 123").Nodes.Count==1, "encrypted SAM graph roundtrip"); Expect<IOException>(()=>ModuleProjectFile.Save(secretGraph,graph));
            // Drawing operations, isolation, persisted graph output and changed-input guard.
            var draw = new DesignDrawing(image); var originalDrawing=draw.Snapshot();
            draw.Line(0,0,2,1,Colors.Red); Check(draw.At(0,0)==Colors.Red && draw.At(2,1)==Colors.Red, "drawing line endpoints");
            draw.Restore(originalDrawing); draw.Rectangle(0,0,2,1,Colors.Blue); Check(draw.At(0,0)==Colors.Blue && draw.At(2,1)==Colors.Blue, "drawing rectangle border");
            draw.Restore(originalDrawing); draw.Fill(1,0,Colors.Red); Check(draw.At(1,0)==Colors.Red && draw.At(2,0)==Colors.Red && draw.At(0,0)!=Colors.Red, "drawing fill connected component");
            Check(new DesignDrawing(image).At(1,0)!=Colors.Red, "drawing never modifies input");
            var designGraph=new ModuleGraph(); var designSource=designGraph.Add(ModuleKind.Load,0,0); designSource.ImagePng=ModuleExecutor.EmbedImage(image); var designNode=designGraph.Add(ModuleKind.DesignEditor,250,0); designGraph.Connect(designSource.Id,designNode.Id,"image");
            designNode.DesignEditPng=ModuleExecutor.EmbedImage(draw.Image()); designNode.DesignEditInputHash=ModuleExecutor.ImageFingerprint(image);
            Check(new DesignDrawing(ModuleExecutor.Run(designGraph,designNode.Id)[designNode.Id].Image!).At(1,0)==Colors.Red, "design graph output");
            string designPath=Path.Combine(dir,"design.jgw");ModuleProjectFile.Save(designPath,designGraph);var designRestored=ModuleProjectFile.Load(designPath);
            Check(new DesignDrawing(ModuleExecutor.Run(designRestored,designNode.Id)[designNode.Id].Image!).At(1,0)==Colors.Red, "design graph project roundtrip");
            designRestored.Nodes.Single(n=>n.Id==designSource.Id).ImagePng=ModuleExecutor.EmbedImage(draw.Image()); Expect<InvalidOperationException>(()=>ModuleExecutor.Run(designRestored,designNode.Id));
            // Layered design editor: isolation, alpha, selection, movement, contour, persistence.
            var blank = DesignCanvas.Blank(5,5,Colors.White); var designDoc = new DesignCanvas(blank); designDoc.AddLayer("رنگ");
            designDoc.Line(1,1,1,1,Colors.Red); Check(new DesignDrawing(designDoc.Composite()).At(1,1)==Colors.Red && new DesignDrawing(designDoc.Composite()).At(0,0)==Colors.White, "visible transparent layer composites over base");
            designDoc.Current.Opacity=50; var blended=new DesignDrawing(designDoc.Composite()).At(1,1);Check(blended.R==255 && blended.G is >=126 and <=128 && blended.B is >=126 and <=128, "layer opacity blends correctly");
            designDoc.Current.Visible=false; Check(new DesignDrawing(designDoc.Composite()).At(1,1)==Colors.White,"hidden layer excluded from composite"); designDoc.Current.Visible=true;designDoc.Current.Opacity=100;
            designDoc.Current.Locked=true;Expect<InvalidOperationException>(()=>designDoc.Line(0,0,0,0,Colors.Red));designDoc.Current.Locked=false;
            designDoc.SelectRectangle(1,1,1,1);designDoc.Line(0,0,4,4,Colors.Blue);Check(designDoc.At(1,1)==Colors.Blue && designDoc.At(0,0).A==0,"drawing respects selection");
            var copiedDesign=designDoc.Copy();designDoc.MoveSelection(2,1);Check(designDoc.At(1,1).A==0 && designDoc.At(3,2)==Colors.Blue && designDoc.Selection![2*5+3],"move transfers only selected pixels and selection");
            var moveBefore=ModuleExecutor.ImageFingerprint(designDoc.Composite());Expect<ArgumentException>(()=>designDoc.MoveSelection(5,0));Check(ModuleExecutor.ImageFingerprint(designDoc.Composite())==moveBefore,"out-of-bounds movement is atomic");
            designDoc.AddLayer("کپی");designDoc.Paste(copiedDesign,0,0);Check(designDoc.At(0,0)==Colors.Blue,"paste into independent layer");
            designDoc.SelectPolygon(new[]{(0,0),(4,0),(0,4)});Check(designDoc.Selection![0] && !designDoc.Selection[24] && designDoc.SelectedCount>3,"free polygon selection");
            designDoc.SelectAll();designDoc.SelectColor(0,0);Check(designDoc.SelectedCount==1,"selection by exact active-layer color");designDoc.InvertSelection();Check(designDoc.SelectedCount==24,"selection inverse");
            var contourNormal=new DesignCanvas(DesignCanvas.Blank(5,5,Colors.Black));contourNormal.Contour(Colors.Black,Colors.Red,1,false);Check(contourNormal.At(0,0)==Colors.Red && contourNormal.At(2,2)==Colors.Black,"contour follows outside boundary");
            var contourRepeat=new DesignCanvas(DesignCanvas.Blank(5,5,Colors.Black));contourRepeat.Contour(Colors.Black,Colors.Red,1,true);Check(contourRepeat.At(0,0)==Colors.Black,"periodic contour joins image edges");
            contourNormal.Ellipse(0,0,4,4,Colors.Blue,1,true);Check(contourNormal.At(2,2)==Colors.Blue,"filled ellipse draws center");
            var importedLayer=new DesignCanvas(DesignCanvas.Blank(5,5,Colors.Transparent));importedLayer.ImportLayer(DesignCanvas.Blank(2,2,Colors.Red),1,2,"لوگو");Check(importedLayer.Layers.Count==2 && importedLayer.At(1,2)==Colors.Red && importedLayer.At(0,0).A==0,"imported raster is placed on an independent transparent layer");
            var additiveSelection=new DesignCanvas(DesignCanvas.Blank(5,5,Colors.Transparent));additiveSelection.SelectRectangle(0,0,0,0);additiveSelection.CombineRectangleSelection(2,2,3,3);Check(additiveSelection.SelectedCount==5,"shift-add selection combines masks");additiveSelection.CombineRectangleSelection(2,2,3,3,true);Check(additiveSelection.SelectedCount==1,"alt-subtract selection removes pixels");
            var subtractFromAll=new DesignCanvas(DesignCanvas.Blank(5,5,Colors.Transparent));subtractFromAll.CombineRectangleSelection(2,2,3,3,true);Check(subtractFromAll.SelectedCount==21,"subtracting from the default all-pixels selection is stable");
            var transformed=new DesignCanvas(DesignCanvas.Blank(4,4,Colors.Transparent));transformed.Line(0,1,0,1,Colors.Red);transformed.FlipActiveLayer(true,false);transformed.RotateActiveLayer(1);Check(transformed.At(2,3)==Colors.Red,"layer flip and quarter-turn rotate pixels");
            var resizedLayer=new DesignCanvas(DesignCanvas.Blank(4,4,Colors.Transparent));resizedLayer.Line(0,0,0,0,Colors.Blue);resizedLayer.ResizeActiveLayer(8,8,0,0);Check(resizedLayer.At(1,1)==Colors.Blue,"active-layer resize uses nearest-neighbor pixel scaling");
            var repeatedLayer=new DesignCanvas(DesignCanvas.Blank(4,4,Colors.Transparent));repeatedLayer.Line(0,0,0,0,Colors.Yellow);repeatedLayer.RepeatActiveLayer(2,2,false,false);Check(repeatedLayer.At(0,0)==Colors.Yellow && repeatedLayer.At(2,0)==Colors.Yellow && repeatedLayer.At(0,2)==Colors.Yellow && repeatedLayer.At(2,2)==Colors.Yellow,"active-layer repeat fills a tiled canvas");
            var mergedLayer=new DesignCanvas(DesignCanvas.Blank(2,2,Colors.White));mergedLayer.AddLayer("نیمه‌شفاف");mergedLayer.Line(0,0,0,0,Colors.Red);mergedLayer.Current.Opacity=50;mergedLayer.MergeDown();var mergedPixel=mergedLayer.At(0,0);Check(mergedLayer.Layers.Count==1 && mergedPixel.R==255 && mergedPixel.G is >=126 and <=128 && mergedPixel.B is >=126 and <=128,"merge-down bakes layer opacity without changing appearance");
            var textLayer=new DesignCanvas(DesignCanvas.Blank(120,50,Colors.Transparent));textLayer.DrawText(1,1,"A",Colors.White,18);Check(textLayer.Current.Pixels.Where((value,index)=>index%4==3).Any(alpha=>alpha>0),"text tool rasterizes glyphs into the active layer");
            var layeredData=designDoc.Save();layeredData.TracePng=ModuleExecutor.EmbedImage(blank);layeredData.TraceOpacity=37;
            var layerGraph=new ModuleGraph();var blankSource=layerGraph.Add(ModuleKind.BlankDesign,0,0);blankSource.Width=5;blankSource.Height=5;var layerEditor=layerGraph.Add(ModuleKind.DesignEditor,250,0);layerGraph.Connect(blankSource.Id,layerEditor.Id,"image");
            layerEditor.DesignEditDocument=layeredData;layerEditor.DesignEditInputHash=ModuleExecutor.ImageFingerprint(blank);
            string layerPath=Path.Combine(dir,"layered.sam");ModuleProjectFile.SaveEncrypted(layerPath,layerGraph,"test pass 123");var layerReload=ModuleProjectFile.LoadEncrypted(layerPath,"test pass 123");
            var loadedLayerData=layerReload.Nodes.Single(n=>n.Id==layerEditor.Id).DesignEditDocument!;Check(loadedLayerData.Layers.Count==3 && loadedLayerData.TraceOpacity==37 && loadedLayerData.TracePng==layeredData.TracePng,"editable layers and tracing survive encrypted project");
            Check(ModuleExecutor.ImageFingerprint(ModuleExecutor.Run(layerReload,layerEditor.Id)[layerEditor.Id].Image!)==ModuleExecutor.ImageFingerprint(designDoc.Composite()),"graph output composites layers and excludes trace");
            loadedLayerData.Layers[0].Opacity=101;Expect<InvalidDataException>(()=>ModuleExecutor.Run(layerReload,layerEditor.Id));
            // Cross-runtime fixture contains only an OpenSSL-generated public key and signatures (test private key discarded).
            using(var fixture=System.Text.Json.JsonDocument.Parse(File.ReadAllText("tests/fixtures/activation-interop.json")))
            using(var fixtureKey=System.Security.Cryptography.ECDsa.Create())
            {
                var f=fixture.RootElement;fixtureKey.ImportFromPem(f.GetProperty("publicKey").GetString()!);string fDevice=f.GetProperty("device").GetString()!;var fTime=DateTimeOffset.FromUnixTimeSeconds(f.GetProperty("now").GetInt64());string fAuth=f.GetProperty("authorization").GetString()!, fLease=f.GetProperty("lease").GetString()!;
                string fPath=Path.Combine(dir,"interop-activation.dat");Check(ActivationStore.AcceptOnline(fixtureKey,fDevice,fAuth,fLease,fTime,fPath),"OpenSSL-signed authorization and PHP-shaped lease validate in .NET");
                Check(ActivationStore.Details(fixtureKey,fDevice,fTime,fPath)?.LicenseUntil==f.GetProperty("licenseExpiresAt").GetInt64(),"site subscription date from signed interoperable lease");
                Check(!ActivationStore.AcceptOnline(fixtureKey,new string('B',64),fAuth,fLease,fTime,fPath),"wrong device rejects interoperable authorization");
            }
            using(var signing=System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256))
            using(var publicKey=System.Security.Cryptography.ECDsa.Create())
            {
                publicKey.ImportSubjectPublicKeyInfo(signing.ExportSubjectPublicKeyInfo(),out _);
                var deviceId=JacquardLicensing.LicenseToken.DeviceDigest("CPU-123456","DISK-789012");var now=DateTimeOffset.UtcNow;var id=Guid.NewGuid();
                var signed=JacquardLicensing.LicenseToken.Issue(signing,deviceId,id,now,TimeSpan.FromDays(7),"نام آزمون");
                var authorization=JacquardLicensing.LicenseToken.IssueAuthorization(signing,deviceId,id,now,"نام آزمون");
                Check(JacquardLicensing.LicenseToken.TryVerifyAuthorization(publicKey,authorization,deviceId,now.AddDays(45),out _) && !JacquardLicensing.LicenseToken.TryVerify(publicKey,authorization,deviceId,now,out _),"long-term device authorization is not a seven-day lease");
                Check(!JacquardLicensing.LicenseToken.TryVerifyAuthorization(publicKey,authorization,JacquardLicensing.LicenseToken.DeviceDigest("CPU-123456","DISK-OTHER"),now,out _),"authorization is checked against the local device");
                long subscriptionEnd=now.AddDays(45).ToUnixTimeSeconds();var authHash=JacquardLicensing.LicenseToken.AuthorizationDigest(authorization);
                var onlineLease=JacquardLicensing.LicenseToken.Issue(signing,deviceId,id,now,TimeSpan.FromDays(7),licenseExpiresAt:subscriptionEnd,activationHash:authHash);
                string onlinePath=Path.Combine(dir,"online-activation.dat");
                Check(!ActivationStore.AcceptOnline(publicKey,deviceId,"not-signed",onlineLease,now,onlinePath) && !ActivationStore.AcceptOnline(publicKey,deviceId,authorization,signed,now,onlinePath),"online acceptance requires matching signed authorization and bound lease");
                Check(ActivationStore.AcceptOnline(publicKey,deviceId,authorization,onlineLease,now,onlinePath) && ActivationStore.Valid(publicKey,deviceId,now,onlinePath),"valid authorization and site lease activate");
                Check(ActivationStore.Details(publicKey,deviceId,now,onlinePath)?.LicenseUntil==subscriptionEnd && !ActivationStore.Valid(publicKey,deviceId,now.AddDays(8),onlinePath),"site subscription date is distinct from the seven-day offline lease");
                var renewed=JacquardLicensing.LicenseToken.Issue(signing,deviceId,id,now.AddDays(8),TimeSpan.FromDays(7),licenseExpiresAt:subscriptionEnd,activationHash:authHash);
                Check(ActivationStore.AcceptOnline(publicKey,deviceId,authorization,renewed,now.AddDays(8),onlinePath),"site may renew leases without replacing long-term code");
                string manualPath=Path.Combine(dir,"manual-authorization.dat");Check(ActivationStore.Accept(publicKey,deviceId,authorization,now,path:manualPath) && ActivationStore.Valid(publicKey,deviceId,now.AddDays(6),manualPath),"manual authorization permits seven days offline");
                Check(!ActivationStore.Valid(publicKey,deviceId,now.AddDays(8),manualPath) && !ActivationStore.Accept(publicKey,deviceId,authorization,now.AddDays(8),path:manualPath),"reentering the same offline authorization does not reset its deadline");

                Check(JacquardLicensing.LicenseToken.TryVerify(publicKey,signed,deviceId,now,out var claims) && claims!.LicenseId==id.ToString("D"),"signed device license validates");
                Check(!JacquardLicensing.LicenseToken.TryVerify(publicKey,signed,JacquardLicensing.LicenseToken.DeviceDigest("CPU-123456","DISK-OTHER"),now,out _),"hardware replacement invalidates license");
                Check(!JacquardLicensing.LicenseToken.TryVerify(publicKey,signed,deviceId,now.AddDays(7),out _),"license expires at the seven-day boundary");
                var parts=signed.Split('.');parts[1]=(parts[1][0]=='A'?"B":"A")+parts[1][1..];Check(!JacquardLicensing.LicenseToken.TryVerify(publicKey,string.Join(".",parts),deviceId,now,out _),"tampered signed payload rejected");
                Expect<ArgumentException>(()=>JacquardLicensing.LicenseToken.Issue(signing,deviceId,id,now,TimeSpan.FromDays(8)));
                Expect<ArgumentException>(()=>JacquardLicensing.LicenseToken.DeviceDigest("UNKNOWN","DISK-789012"));
                using(var embeddedKey=ActivationStore.PublicKey())
                {
                    Check(embeddedKey is not null,"configured public key is embedded for the activation build");
                    string? expectedKeyFile=Environment.GetEnvironmentVariable("JACQUARD_EXPECTED_LICENSE_KEY");
                    if(!string.IsNullOrWhiteSpace(expectedKeyFile))
                    {
                        using var expectedKey=System.Security.Cryptography.ECDsa.Create();expectedKey.ImportFromPem(File.ReadAllText(expectedKeyFile));
                        Check(embeddedKey!.ExportSubjectPublicKeyInfo().SequenceEqual(expectedKey.ExportSubjectPublicKeyInfo()),"embedded public key matches the owner's public key");
                        string fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(embeddedKey.ExportSubjectPublicKeyInfo()));
                        Check(fingerprint=="A57EACD7B17820C2BD088DF085BEE2905A6B18561B3211AF3DECD21A9DAF6F33","expected owner key fingerprint");
                    }
                }
                string contactPath=Path.Combine(dir,"contact.dat");var contact=new SiteReporting.Contact("آزمایش","09123456789","تهران");SiteReporting.SaveContact(contact,contactPath);Check(SiteReporting.LoadContact(contactPath)==contact,"contact profile persists with DPAPI");
                string testActivationPath=Path.Combine(dir,"activation-test.dat");
                Check(ActivationStore.Accept(publicKey,deviceId,signed,now,path:testActivationPath) && ActivationStore.Valid(publicKey,deviceId,now,testActivationPath),"activation accepts a signed device-bound lease");
                var licenseDetails=ActivationStore.Details(publicKey,deviceId,now,testActivationPath);Check(licenseDetails is not null && licenseDetails.Value.Claims.CustomerName=="نام آزمون" && licenseDetails.Value.ManualToken==signed,"manual signed license displays name and can be reported once");
                Check(ActivationStore.Accept(publicKey,deviceId,signed,now,path:testActivationPath,manual:false) && ActivationStore.Details(publicKey,deviceId,now,testActivationPath)?.ManualToken is null,"online codes are not resubmitted as manual authorizations");

                Check(!ActivationStore.Valid(publicKey,JacquardLicensing.LicenseToken.DeviceDigest("CPU-123456","DISK-OTHER"),now,testActivationPath),"changed hardware does not unlock the app");
                Check(!ActivationStore.Valid(publicKey,deviceId,now.AddDays(8),testActivationPath) && !ActivationStore.Valid(publicKey,deviceId,now.AddMinutes(-6),testActivationPath),"expired or rolled-back clock rejects activation");
                string tokenFile=Path.Combine(dir,"activation.lic");File.WriteAllText(tokenFile,signed+"\n");Check(ActivationStore.ReadTokenFile(tokenFile)==signed && ActivationStore.Accept(publicKey,deviceId,ActivationStore.ReadTokenFile(tokenFile),now,path:testActivationPath),"offline license file reads and validates");
                File.WriteAllText(tokenFile,new string('x',8193));Expect<InvalidDataException>(()=>ActivationStore.ReadTokenFile(tokenFile));
                ActivationStore.Clear(testActivationPath);Check(!ActivationStore.Valid(publicKey,deviceId,now,testActivationPath),"pending online status can clear a cached lease");
                ActivationStore.Revoke(testActivationPath);Check(ActivationStore.IsRevoked(testActivationPath) && !ActivationStore.Accept(publicKey,deviceId,signed,now,path:testActivationPath),"online revocation prevents offline reuse of an old code");
                Check(ActivationStore.Accept(publicKey,deviceId,signed,now,allowRevoked:true,path:testActivationPath) && ActivationStore.Valid(publicKey,deviceId,now,testActivationPath),"signed online reapproval restores activation");

            }
            var arcCanvas=new DesignCanvas(DesignCanvas.Blank(7,7,Colors.White));arcCanvas.Arc(0,0,6,6,Colors.Red);Check(arcCanvas.At(3,0)==Colors.Red && arcCanvas.At(0,3)==Colors.Red && arcCanvas.At(3,6)==Colors.White,"upper elliptical arc");
            var arcLower=new DesignCanvas(DesignCanvas.Blank(7,7,Colors.White));arcLower.Arc(0,0,6,6,Colors.Blue,1,true);Check(arcLower.At(3,6)==Colors.Blue && arcLower.At(3,0)==Colors.White,"lower elliptical arc");
            var arcRight=new DesignCanvas(DesignCanvas.Blank(9,9,Colors.White));arcRight.ArcSection(0,0,8,8,Colors.Red,1,270,180);Check(arcRight.At(8,4)==Colors.Red && arcRight.At(0,4)==Colors.White,"right half arc");
            var arcQuarter=new DesignCanvas(DesignCanvas.Blank(9,9,Colors.White));arcQuarter.ArcSection(0,0,8,8,Colors.Blue,1,180,90);Check(arcQuarter.At(0,4)==Colors.Blue && arcQuarter.At(4,0)==Colors.Blue && arcQuarter.At(8,4)==Colors.White,"upper left quarter arc");
            Expect<ArgumentException>(()=>arcQuarter.ArcSection(0,0,8,8,Colors.Red,1,0,361));
            var blankSettings=new DesignBlankSettings(120,80,32.5,25);blankSettings.Validate();Expect<ArgumentException>(()=>new DesignBlankSettings(0,80,32,25).Validate());Expect<ArgumentException>(()=>new DesignBlankSettings(100,100,double.NaN,25).Validate());
            var soloGraph=new ModuleGraph();var soloNode=soloGraph.Add(ModuleKind.DesignEditor,0,0);Expect<InvalidOperationException>(()=>ModuleExecutor.Run(soloGraph,soloNode.Id));soloNode.DesignStandalone=true;soloNode.DesignWidth=120;soloNode.DesignHeight=80;soloNode.DesignWarpDensity=32.5;soloNode.DesignWeftDensity=25;
            var soloBlank=DesignCanvas.Blank(120,80,Colors.White);var soloDrawing=new DesignCanvas(soloBlank);soloDrawing.Line(2,3,2,3,Colors.Black);soloNode.DesignEditInputHash=ModuleExecutor.ImageFingerprint(soloBlank);soloNode.DesignEditDocument=soloDrawing.Save();
            var soloOutput=ModuleExecutor.Run(soloGraph,soloNode.Id)[soloNode.Id].Image!;Check(soloOutput.PixelWidth==120 && new DesignDrawing(soloOutput).At(2,3)==Colors.Black,"standalone design creates and edits white canvas without input");
            string soloPath=Path.Combine(dir,"solo.sam");ModuleProjectFile.SaveEncrypted(soloPath,soloGraph,"test pass 123");var soloReload=ModuleProjectFile.LoadEncrypted(soloPath,"test pass 123");Check(soloReload.Nodes[0].DesignWarpDensity==32.5 && soloReload.Nodes[0].DesignWeftDensity==25 && ModuleExecutor.Run(soloReload,soloNode.Id)[soloNode.Id].Image!.PixelWidth==120,"standalone densities and drawing survive encrypted project");
            var newInput=soloReload.Add(ModuleKind.Load,250,0);newInput.ImagePng=ModuleExecutor.EmbedImage(soloBlank);soloReload.Connect(newInput.Id,soloNode.Id,"image");Expect<InvalidOperationException>(()=>ModuleExecutor.Run(soloReload,soloNode.Id));
            var nearPalette=new PaletteResult(8,1,3,new[]{0xC80000,0xCD0000,0x0000CC},new byte[]{0,0,0,1,1,1,2,2},new[]{3,3,2});
            var nearReduced=PaletteSimilarity.Reduce(nearPalette,new bool[3],2,8);Check(nearReduced.Palette.Colors.Length==2 && nearReduced.Palette.Counts.Sum()==8 && nearReduced.Palette.Colors.Contains(0x0000CC),"RGB-similar colors merge before applying maximum, preserving a distinct color");
            var lockedNear=PaletteSimilarity.Merge(nearPalette,new[]{true,true,false},8);Check(lockedNear.Locks.Count(x=>x)==2 && lockedNear.Palette.Colors.Length==3,"nearby locked colors are both preserved");
            Check(PaletteSimilarity.Merge(nearPalette,new bool[3],0).Palette.Colors.Length==3,"zero RGB threshold disables merging");
            var nearImage=DesignProcessor.RenderColors(nearPalette);var colorGraph=new ModuleGraph();var colorSource=colorGraph.Add(ModuleKind.Load,0,0);colorSource.ImagePng=ModuleExecutor.EmbedImage(nearImage);var colorNode=colorGraph.Add(ModuleKind.Colors,200,0);colorNode.ColorLimit=2;colorGraph.Connect(colorSource.Id,colorNode.Id,"image");var automaticColors=ModuleExecutor.Run(colorGraph,colorNode.Id)[colorNode.Id].Palette!;Check(colorNode.ColorDistance==12 && automaticColors.Colors.Length==2 && automaticColors.Colors.Contains(0x0000CC),"new color module automatically merges near colors before reducing");
            string colorGraphPath=Path.Combine(dir,"rgb-threshold.jgw");ModuleProjectFile.Save(colorGraphPath,colorGraph);var colorGraphReload=ModuleProjectFile.Load(colorGraphPath);Check(colorGraphReload.Nodes.Single(n=>n.Id==colorNode.Id).ColorDistance==12 && ModuleExecutor.Run(colorGraphReload,colorNode.Id)[colorNode.Id].Palette!.Colors.SequenceEqual(automaticColors.Colors),"graph persists RGB similarity threshold and result");
            var wideRaw=new byte[5001*2*4];for(int i=0;i<wideRaw.Length;i+=4){wideRaw[i]=17;wideRaw[i+1]=40;wideRaw[i+2]=90;wideRaw[i+3]=120;}var wideImage=BitmapSource.Create(5001,2,96,96,PixelFormats.Bgra32,null,wideRaw,5001*4);var widePng=new PngBitmapEncoder();widePng.Frames.Add(BitmapFrame.Create(wideImage));string widePath=Path.Combine(dir,"wide.png");using(var wideFile=File.Create(widePath))widePng.Save(wideFile);
            var originalWide=ImageLoader.Load(widePath,0);var limitedWide=ImageLoader.Load(widePath,0,true);var limitedPixel=new byte[4];limitedWide.Image.CopyPixels(new System.Windows.Int32Rect(0,0,1,1),limitedPixel,4,0);Check(originalWide.Image.PixelWidth==5001 && limitedWide.Image.PixelWidth==4000 && limitedWide.Image.PixelHeight==2 && limitedWide.OriginalWidth==5001 && limitedPixel[3]==120,"image import width cap is opt-in, proportional and preserves alpha");
            byte[] colorPixels={0,0,255,255, 0,255,0,255, 255,0,0,255, 32,32,32,0};var colorBitmap=BitmapSource.Create(4,1,96,96,PixelFormats.Bgra32,null,colorPixels,16);var indexedImport=ImageLoader.LimitColors(colorBitmap,2);Check(indexedImport.Format==PixelFormats.Indexed8 && indexedImport.PixelWidth==4 && indexedImport.Palette!.Colors.Count<=2 && indexedImport.Palette.Colors.All(c=>c.A==255),"raster import becomes an opaque indexed palette with the requested maximum");
            var colorEncoder=new PngBitmapEncoder();colorEncoder.Frames.Add(BitmapFrame.Create(colorBitmap));string colorPath=Path.Combine(dir,"color-import.png");using(var colorFile=File.Create(colorPath))colorEncoder.Save(colorFile);var importedColors=ImageLoader.Load(colorPath,0,true,true);Check(importedColors.ColorLimitApplied && importedColors.Image.Format==PixelFormats.Indexed8 && importedColors.Image.Palette!.Colors.Count<=ImageLoader.MaxImportColors,"opt-in color import reports and preserves the 256-color cap");
            var masksGraph=new ModuleGraph();var masksSource=masksGraph.Add(ModuleKind.Load,0,0);masksSource.ImagePng=ModuleExecutor.EmbedImage(b.Image);var maskNode=masksGraph.Add(ModuleKind.RectangleMask,250,0);maskNode.MaskX=1;maskNode.MaskWidth=1;var applyMaskNode=masksGraph.Add(ModuleKind.ApplyMask,500,0);applyMaskNode.MaskFill="#112233";masksGraph.Connect(masksSource.Id,maskNode.Id,"image");masksGraph.Connect(masksSource.Id,applyMaskNode.Id,"image");masksGraph.Connect(maskNode.Id,applyMaskNode.Id,"mask");
            var graphMaskResult=ModuleExecutor.Run(masksGraph,applyMaskNode.Id);Check(graphMaskResult[maskNode.Id].Type==ModuleData.Mask && graphMaskResult[applyMaskNode.Id].Image!.PixelWidth==3,"graph mask ports execute connected branches");Expect<ArgumentException>(()=>masksGraph.Connect(masksSource.Id,applyMaskNode.Id,"mask"));
            string maskPath=Path.Combine(dir,"mask-graph.sam");ModuleProjectFile.SaveEncrypted(maskPath,masksGraph,"user pass 123");var restoredMasks=ModuleProjectFile.LoadEncrypted(maskPath,"user pass 123");Check(DesignAnalysis.ReadBinary(ModuleExecutor.Run(restoredMasks,maskNode.Id)[maskNode.Id].Image!).SequenceEqual(DesignAnalysis.ReadBinary(rectMask)),"mask settings and connections survive encrypted project roundtrip");
            var paletteGraph=new ModuleGraph();var paletteA=paletteGraph.Add(ModuleKind.Load,0,0);paletteA.ImagePng=ModuleExecutor.EmbedImage(b.Image);var paletteB=paletteGraph.Add(ModuleKind.Load,0,200);paletteB.ImagePng=paletteA.ImagePng;var colorA=paletteGraph.Add(ModuleKind.Colors,250,0);var colorB=paletteGraph.Add(ModuleKind.Colors,250,200);var paletteMatch=paletteGraph.Add(ModuleKind.MatchPalette,500,0);paletteGraph.Connect(paletteA.Id,colorA.Id,"image");paletteGraph.Connect(paletteB.Id,colorB.Id,"image");paletteGraph.Connect(colorA.Id,paletteMatch.Id,"palette");paletteGraph.Connect(colorB.Id,paletteMatch.Id,"reference");var paletteOutput=ModuleExecutor.Run(paletteGraph,paletteMatch.Id)[paletteMatch.Id];Check(paletteOutput.Type==ModuleData.Palette && paletteOutput.Palette!.Counts.Sum()==pixels.Length,"reference palette graph module produces reusable palette");
            var noteGraph=new ModuleGraph();noteGraph.Annotations.Add(new GraphAnnotation {IsFrame=true,X=30,Y=50,Width=350,Height=140,Text="گروه",Color="#E8A958"});noteGraph.Annotations.Add(new GraphAnnotation {X=80,Y=90,Width=120,Height=50,Text="متن",Color="#123ABC"});
            string notesPath=Path.Combine(dir,"workspace-notes.sam");ModuleProjectFile.SaveEncrypted(notesPath,noteGraph,"test pass 123");var notesReload=ModuleProjectFile.LoadEncrypted(notesPath,"test pass 123");Check(notesReload.Annotations.Count==2 && notesReload.Annotations[0].IsFrame && notesReload.Annotations[1].Text=="متن","workspace frames and notes survive encrypted project");notesReload.Annotations[0].Width=-1;Expect<InvalidDataException>(()=>notesReload.Validate());
            var spliceGraph=new ModuleGraph();var spliceSource=spliceGraph.Add(ModuleKind.Load,0,0);spliceSource.ImagePng=ModuleExecutor.EmbedImage(b.Image);var spliceTarget=spliceGraph.Add(ModuleKind.Resize,500,0);spliceTarget.Width=3;spliceTarget.Height=2;spliceGraph.Connect(spliceSource.Id,spliceTarget.Id,"image");var originalEdge=spliceGraph.Edges.Single();
            Check(spliceGraph.InsertionPorts(originalEdge,ModuleKind.Resize).Contains("image") && spliceGraph.InsertionPorts(originalEdge,ModuleKind.Colors).Count==0,"splice offers only bypass-compatible modules");
            Expect<ArgumentException>(()=>spliceGraph.InsertBetween(originalEdge,ModuleKind.Colors,"image",250,0));Check(spliceGraph.Nodes.Count==2 && spliceGraph.Edges.Single()==originalEdge,"failed splice is atomic");
            var inserted=spliceGraph.InsertBetween(originalEdge,ModuleKind.Resize,"image",250,0);inserted.Width=1;inserted.Height=1;
            var pass=ModuleExecutor.Run(spliceGraph,spliceTarget.Id);Check(pass[inserted.Id].Image!.PixelWidth==b.Image.PixelWidth && pass[spliceTarget.Id].Image!.PixelWidth==3,"pending splice bypasses default output");
            var testPreview=ModuleExecutor.Run(spliceGraph,inserted.Id,inserted.Id);Check(testPreview[inserted.Id].Image!.PixelWidth==1 && ModuleExecutor.Run(spliceGraph,spliceTarget.Id)[inserted.Id].Image!.PixelWidth==b.Image.PixelWidth,"preview does not activate pending splice");
            string splicePath=Path.Combine(dir,"pending-splice.sam");ModuleProjectFile.SaveEncrypted(splicePath,spliceGraph,"test pass 123");var loadedSplice=ModuleProjectFile.LoadEncrypted(splicePath,"test pass 123");Check(loadedSplice.Nodes.Single(n=>n.Id==inserted.Id).PendingInsertionPort=="image" && ModuleExecutor.Run(loadedSplice,spliceTarget.Id)[inserted.Id].Image!.PixelWidth==b.Image.PixelWidth,"pending bypass survives encrypted project");
            Check(loadedSplice.RemovePendingSplice(inserted.Id) && loadedSplice.Edges.Single()==originalEdge && loadedSplice.Nodes.Single(n=>n.Id==spliceTarget.Id).Width==3,"removing pending splice restores connection and downstream settings");
            inserted.PendingInsertionPort=null;Check(ModuleExecutor.Run(spliceGraph,spliceTarget.Id)[inserted.Id].Image!.PixelWidth==1 && spliceTarget.Width==3,"confirmed splice propagates output while preserving downstream settings");
            var graphResize = graph.Add(ModuleKind.Resize, 250, 0); graphResize.Width=3; graphResize.Height=2; graph.Connect(graphLoad.Id, graphResize.Id, "image");
            var graphOtherResize = graph.Add(ModuleKind.Resize, 250, 180); graphOtherResize.Width=6; graphOtherResize.Height=4; graph.Connect(graphLoad.Id,graphOtherResize.Id,"image");
            var graphColors = graph.Add(ModuleKind.Colors, 500, 0); graphColors.ColorLimit=2; graph.Connect(graphResize.Id,graphColors.Id,"image");
            var graphWeaves = graph.Add(ModuleKind.Weaves, 500, 180); graphWeaves.Weaves.Add(PatternLibrary.Presets[0].Pattern); graphWeaves.WeaveNames.Add("plain");
            var graphApply = graph.Add(ModuleKind.ApplyWeaves, 750, 0); graph.Connect(graphColors.Id,graphApply.Id,"palette"); graph.Connect(graphWeaves.Id,graphApply.Id,"weaves");
            var graphFloat = graph.Add(ModuleKind.Floats, 1000, 0); graphFloat.FloatMinimum=2; graph.Connect(graphApply.Id,graphFloat.Id,"fabric");
            var graphTension=graph.Add(ModuleKind.Tension,1250,0); graph.Connect(graphFloat.Id,graphTension.Id,"fabric");
            var graphWeft=graph.Add(ModuleKind.Weft,1500,0); graphWeft.Machine=new MachineSetup(AbsoluteLayout:true,BoxEnabled:true,DesignStart:"1",WeftStart:"0",WeftCount:"1"); graph.Connect(graphTension.Id,graphWeft.Id,"fabric");
            var graphMachine=graph.Add(ModuleKind.Machine,1750,0); graph.Connect(graphWeft.Id,graphMachine.Id,"fabric");
            var graphSimulation=graph.Add(ModuleKind.Simulation,1750,200); graphSimulation.Simulation=new SimulationSettings(Mode:0); graph.Connect(graphWeft.Id,graphSimulation.Id,"fabric");
            var executed=ModuleExecutor.Run(graph,graphMachine.Id); Check(executed[graphMachine.Id].Image!.PixelWidth==4 && executed[graphTension.Id].Analysis is not null && executed[graphWeft.Id].Composition!.RowWefts.Length==2, "connected modules execute real image, weave, float, analysis, weft and machine data");
            Check(ModuleExecutor.Run(graph,graphSimulation.Id)[graphSimulation.Id].Image is not null && ModuleExecutor.Run(graph,graphOtherResize.Id)[graphOtherResize.Id].Image!.PixelWidth==6, "independent image and simulation branches execute");
            Expect<ArgumentException>(()=>graph.Connect(graphColors.Id,graphFloat.Id,"fabric")); Expect<ArgumentException>(()=>graph.Connect(graphTension.Id,graphFloat.Id,"fabric"));
            Check(graph.Edges.Any(e=>e.From==graphApply.Id && e.To==graphFloat.Id), "failed connection is atomic and leaves original edge");
            var secondWeft = graph.Add(ModuleKind.Weft,1900,0); graph.Connect(graphWeft.Id,secondWeft.Id,"fabric"); Expect<InvalidOperationException>(()=>ModuleExecutor.Run(graph,secondWeft.Id)); graph.Remove(secondWeft.Id);
            var lateSelvedge = graph.Add(ModuleKind.Selvedge,1900,0); graph.Connect(graphWeft.Id,lateSelvedge.Id,"fabric"); Expect<InvalidOperationException>(()=>ModuleExecutor.Run(graph,lateSelvedge.Id)); graph.Remove(lateSelvedge.Id);
            string graphPath=Path.Combine(dir,"workflow.jgw"); ModuleProjectFile.Save(graphPath,graph); var graphRestored=ModuleProjectFile.Load(graphPath); Check(graphRestored.Nodes.Count==graph.Nodes.Count && ModuleExecutor.Run(graphRestored,graphMachine.Id)[graphMachine.Id].Image!.PixelWidth==4, "graph, embedded source, patterns, settings and connections survive round trip");
            string presetFolder=Path.Combine(dir,"workflow-presets");var presetStore=new WorkflowPresetStore(presetFolder);var savedPreset=presetStore.Save("Starter chain",graph);var reopenedPresetStore=new WorkflowPresetStore(presetFolder);var presetList=reopenedPresetStore.List();var loadedPreset=reopenedPresetStore.Load(savedPreset.Id);
            Check(presetList.Count==1 && presetList[0].Name=="Starter chain" && loadedPreset.Nodes.Count==graph.Nodes.Count && loadedPreset.Edges.Count==graph.Edges.Count,"custom workflow presets persist names, modules, and connections locally");
            Expect<ArgumentException>(()=>reopenedPresetStore.Save("starter CHAIN",graph));reopenedPresetStore.Delete(savedPreset.Id);Check(reopenedPresetStore.List().Count==0 && !Directory.EnumerateFiles(presetFolder,"*.sam").Any(),"custom workflow presets support duplicate protection and deletion");
            var editedInput=ModuleExecutor.Run(graph,graphResize.Id)[graphResize.Id].Image!;
            var editing=new WorkflowSession(editedInput); editing.ApplySize(3,2); editing.ApplyColors(2); editing.MergeColors(0,1); editing.SetColorLock(0,true);
            graphColors.ColorEdit=new ModuleColorEdit(ModuleExecutor.ImageFingerprint(editedInput),editing.Palette!,editing.LockedColors);
            Check(ModuleExecutor.Run(graph,graphApply.Id)[graphColors.Id].Palette!.Colors.Length==1, "graph propagates edited palette into downstream weave mapping");
            ModuleProjectFile.Save(graphPath,graph); var editRestored=ModuleProjectFile.Load(graphPath); var savedEdit=editRestored.Nodes.Single(n=>n.Id==graphColors.Id).ColorEdit!;
            Check(savedEdit.Locks.Single() && savedEdit.Palette.Counts.Single()==6 && ModuleExecutor.Run(editRestored,graphApply.Id)[graphColors.Id].Palette!.Indices.SequenceEqual(editing.Palette!.Indices), "graph palette edits and locks survive project roundtrip");
            editRestored.Nodes.Single(n=>n.Id==graphResize.Id).Width=2; Expect<InvalidOperationException>(()=>ModuleExecutor.Run(editRestored,graphApply.Id));
            graphColors.ColorEdit=new ModuleColorEdit(ModuleExecutor.ImageFingerprint(editedInput), editing.Palette! with { Counts=new[]{99} }, editing.LockedColors); Expect<InvalidDataException>(()=>graph.Validate()); graphColors.ColorEdit=null;
            var designer=graph.Add(ModuleKind.CreateWeave, 500, 350); designer.Weaves.Add(PatternLibrary.Presets[0].Pattern); designer.WeaveNames.Add("designed");
            graph.Connect(designer.Id,graphApply.Id,"weaves"); Check(ModuleExecutor.Run(graph,graphApply.Id)[designer.Id].Weaves!.Count==1, "independent weave designer node feeds a downstream mapping");
            ModuleProjectFile.Save(graphPath,graph); var designerRestored=ModuleProjectFile.Load(graphPath); Check(designerRestored.Nodes.Single(n=>n.Id==designer.Id).Weaves.Single().Values.SequenceEqual(designer.Weaves[0].Values) && ModuleExecutor.Run(designerRestored,graphApply.Id)[graphApply.Id].Image is not null, "designed weave node survives project roundtrip and runs");
            designer.Weaves.Add(PatternLibrary.Presets[0].Pattern); designer.WeaveNames.Add("too many"); Expect<InvalidDataException>(()=>graph.Validate()); designer.Weaves.RemoveAt(1); designer.WeaveNames.RemoveAt(1);
            var cropNode=graph.Add(ModuleKind.Crop,0,400); graph.Connect(graphResize.Id,cropNode.Id,"image");
            var inputImage=ModuleExecutor.Run(graph,graphResize.Id)[graphResize.Id].Image!; string inputHash=ModuleExecutor.ImageFingerprint(inputImage);
            var fullCrop=new GraphCrop(0,0,3,2,inputHash);
            Check(GraphImageOperations.FindPixel(3,2,59,39,60,40)==(2,1) && GraphImageOperations.FindPixel(3,2,60,0,60,40) is null && GraphImageOperations.FindPixel(3,2,double.NaN,0,60,40) is null, "crop pointer maps correctly with scaling and rejects invalid coordinates");
            Check(GraphImageOperations.Cut(fullCrop,CropDirection.Left,1,0) == new GraphCrop(1,0,2,2,inputHash) && GraphImageOperations.Cut(fullCrop,CropDirection.Right,1,0).Width==2 && GraphImageOperations.Cut(fullCrop,CropDirection.Top,0,1).Height==1 && GraphImageOperations.Cut(fullCrop,CropDirection.Bottom,0,0).Height==1, "crop discards selected side and retains clicked boundary pixel");
            cropNode.Crop=GraphImageOperations.Cut(fullCrop,CropDirection.Left,1,0);
            var cropped=ModuleExecutor.Run(graph,cropNode.Id)[cropNode.Id].Image!; Check(cropped.PixelWidth==2 && cropped.PixelHeight==2, "crop node executes selected rectangle");
            var repeatNode=graph.Add(ModuleKind.Repeat,250,400); repeatNode.RepeatColumns=2; repeatNode.RepeatRows=2; graph.Connect(cropNode.Id,repeatNode.Id,"image");
            var repeatSource=BitmapSource.Create(2,2,96,96,PixelFormats.Gray8,null,new byte[]{0,64,128,255},2); repeatSource.Freeze();
            byte[] Gray(BitmapSource im) { var g=new FormatConvertedBitmap(im,PixelFormats.Gray8,null,0); var data=new byte[im.PixelWidth*im.PixelHeight]; g.CopyPixels(data,im.PixelWidth,0); return data; }
            Check(Gray(GraphImageOperations.Repeat(repeatSource,2,2,RepeatMode.Straight)).SequenceEqual(new byte[]{0,64,0,64,128,255,128,255,0,64,0,64,128,255,128,255}), "straight repeat preserves pixels");
            Check(Gray(GraphImageOperations.Repeat(repeatSource,2,2,RepeatMode.HalfWidth)).SequenceEqual(new byte[]{0,64,0,64,128,255,128,255,64,0,64,0,255,128,255,128}), "half-width repeat offsets alternating rows and wraps edges");
            Check(Gray(GraphImageOperations.Repeat(repeatSource,2,2,RepeatMode.HalfHeight)).SequenceEqual(new byte[]{0,64,128,255,128,255,0,64,0,64,128,255,128,255,0,64}), "half-height repeat offsets alternating columns and wraps edges");
            Expect<ArgumentException>(()=>GraphImageOperations.Repeat(repeatSource,int.MaxValue,int.MaxValue,RepeatMode.Straight));
            Check(ModuleExecutor.Run(graph,repeatNode.Id)[repeatNode.Id].Image!.PixelWidth==4, "repeat node processes crop output");
            var reportNode=graph.Add(ModuleKind.Report,500,400); graph.Connect(graphResize.Id,reportNode.Id,"report"); graph.Connect(graphColors.Id,reportNode.Id,"report"); graph.Connect(designer.Id,reportNode.Id,"report"); graph.Connect(repeatNode.Id,reportNode.Id,"report");
            graph.Connect(graphResize.Id,reportNode.Id,"report"); graph.Disconnect(designer.Id,reportNode.Id,"report"); Check(graph.Edges.Count(e=>e.To==reportNode.Id)==3, "report disconnect removes only the chosen input"); graph.Connect(designer.Id,reportNode.Id,"report"); var reportValues=ModuleExecutor.Run(graph,reportNode.Id)[reportNode.Id].ReportItems!;
            Check(reportValues.Count==4 && reportValues.Any(x=>x.Value.Palette is not null) && reportValues.Any(x=>x.Value.Weaves is not null), "report aggregates independent connected module types without duplicate links");
            var secondReport=graph.Add(ModuleKind.Report,750,400); graph.Connect(reportNode.Id,secondReport.Id,"report"); Expect<ArgumentException>(()=>graph.Connect(secondReport.Id,reportNode.Id,"report")); graph.Remove(secondReport.Id);
            var capacity=new ModuleGraph(); var capacityReport=capacity.Add(ModuleKind.Report,0,0); for(int i=0;i<16;i++) capacity.Connect(capacity.Add(ModuleKind.Load,0,0).Id,capacityReport.Id,"report"); Expect<ArgumentException>(()=>capacity.Connect(capacity.Add(ModuleKind.Load,0,0).Id,capacityReport.Id,"report")); Check(capacity.Edges.Count==16, "report input is capped without partial connection");
            var previousWires=graph.Edges.ToArray(); var oldCoords=graph.Nodes.Select(n=>(n.X,n.Y)).ToArray(); Expect<ArgumentException>(()=>graph.Arrange(0,1)); Check(graph.Nodes.Select(n=>(n.X,n.Y)).SequenceEqual(oldCoords), "invalid layout is atomic"); graph.Arrange(1,1); Check(graph.Nodes.Select(n=>(n.X,n.Y)).Distinct().Count()==graph.Nodes.Count, "layout expands columns for insufficient capacity");
            graph.Arrange(5,4); Check(graph.Edges.SequenceEqual(previousWires) && graph.Nodes[1].X==390 && graph.Nodes[4].Y==250, "grid layout positions nodes without changing connections");
            string graphSam=Path.Combine(dir,"graph.sam"); ModuleProjectFile.Save(graphSam,graph); var loadedSam=ModuleProjectFile.Load(graphSam); Check(ModuleProjectFile.IsGraph(graphSam) && loadedSam.Nodes.Single(n=>n.Id==cropNode.Id).Crop==cropNode.Crop && ModuleExecutor.Run(loadedSam,reportNode.Id)[reportNode.Id].ReportItems!.Count==4, "SAM graph persists crop, repeat and multiple report links");
            loadedSam.Nodes.Single(n=>n.Id==graphResize.Id).Width=2; Expect<InvalidOperationException>(()=>ModuleExecutor.Run(loadedSam,reportNode.Id));
            graphRestored.Disconnect(graphApply.Id,"weaves"); Expect<InvalidOperationException>(()=>ModuleExecutor.Run(graphRestored,graphMachine.Id));
            var manual = new WorkflowSession(b.Image); manual.ApplySize(3, 2); manual.ApplyColors(50);
            var firstPattern = new WeavePattern(1, 1, new byte[] {0}); var targetPattern = new WeavePattern(1, 1, new byte[] {255});
            manual.AssignPattern(0, firstPattern); manual.AssignPattern(1, targetPattern);
            Check(DesignProcessor.NearestRemainingColor(manual.Palette!, 0) == 1, "nearest removal target");
            manual.MergeColors(0, 1);
            Check(manual.Palette!.Colors.Length == 1 && manual.Palette.Colors[0] == 0xFFFFFF && manual.Palette.Counts[0] == 6 && manual.Palette.Indices.All(i => i == 0), "merge pixels and target counts");
            Check(ReferenceEquals(manual.Patterns[0], targetPattern) && manual.CanSave, "merge preserves target weave");
            Expect<ArgumentException>(() => manual.MergeColors(0, 0));
            Check(manual.Palette.Colors.Length == 1 && manual.Palette.Counts[0] == 6, "invalid merge preserves state");
            string mergedProject = Path.Combine(dir, "merged.sam");
            ProjectFile.Save(mergedProject, new ProjectState(manual, "sample.bmp", "3", "2", "50", "Colors", false, 1, new string?[] { "target.bmp" }), Array.Empty<string>());
            Check(!ModuleProjectFile.IsGraph(mergedProject), "legacy SAM is distinguished from graph SAM"); Expect<IOException>(()=>ModuleProjectFile.Save(mergedProject,graph));
            var mergedRestored = ProjectFile.Load(mergedProject);
            Check(mergedRestored.Session.Palette!.Counts.SequenceEqual(new[] {6}) && mergedRestored.Session.Patterns[0]!.Values.SequenceEqual(new byte[] {255}), "SAM persists merged palette and weave");
            var multi = new PaletteResult(5, 1, 3, new[] {0x000000, 0x121212, 0xFFFFFF}, new byte[] {0, 1, 2, 0, 2}, new[] {2, 1, 2});
            Check(DesignProcessor.NearestRemainingColor(multi, 0) == 1, "nearest uses RGB distance");
            var mergedUp = DesignProcessor.MergeColors(multi, 0, 2);
            Check(mergedUp.Colors.SequenceEqual(new[] {0x121212, 0xFFFFFF}) && mergedUp.Indices.SequenceEqual(new byte[] {1, 0, 1, 1, 1}) && mergedUp.Counts.SequenceEqual(new[] {1, 4}), "merge handles source before target");
            var mergedDown = DesignProcessor.MergeColors(multi, 2, 0);
            Check(mergedDown.Indices.SequenceEqual(new byte[] {0, 1, 0, 0, 0}) && mergedDown.Counts.SequenceEqual(new[] {4, 1}), "merge handles source after target");
            var kept = DesignProcessor.KeepColors(multi, new[]{0,2}); Check(kept.Indices.SequenceEqual(new byte[]{0,0,1,0,1}) && kept.Counts.SequenceEqual(new[]{3,2}), "bulk deletion maps each color to nearest remaining color");
            var bulkMerge = DesignProcessor.KeepColors(multi, new[]{2}, 2); Check(bulkMerge.Counts.Single() == 5 && bulkMerge.Colors.Single() == 0xFFFFFF, "multiple colors merge into selected target");
            Check(PreviewHitTest.ColorsInRectangle(multi, 21,0, 0,9, 50,10).SequenceEqual(new[]{0,1,2}), "reverse rectangle selects all intersecting colors");
            Check(PreviewHitTest.ColorsInRectangle(multi, -3,0, 9,9, 50,10).SequenceEqual(new[]{0}), "rectangle clips to image bounds");
            Check(PreviewHitTest.ColorsInRectangle(multi, -30,-2,-1,2,50,10).Length == 0, "rectangle outside image selects nothing");
            Check(MachineFileNaming.SuggestedName(4) == "design6.jc5" && MachineFileNaming.ValidDestination("design6.jc5", 4) && MachineFileNaming.ValidDestination("طرح۶.jc5", 4), "JC6 uses jc5 extension with 6");
            Check(!MachineFileNaming.ValidDestination("design.jc5", 4) && !MachineFileNaming.ValidDestination("design6.jc6", 4) && MachineFileNaming.ValidDestination("design.jc5", 1) && MachineFileNaming.ValidDestination("bonas.jc5", 5), "JC6 and Bonas naming validation");
            var colorStats = new PaletteEntry { ColorCode = "#ABCDEF", PixelCount = 25, Percent = 25.0 };
            Check(colorStats.ColorCode == "#ABCDEF" && colorStats.PixelCount == 25 && colorStats.Percent == 25.0, "color stats fields");
            // Per-user bank writes self-contained immutable copies and survives a new bank instance.
            string bankDir = Path.Combine(dir, "weave-bank"); var bank = new WeaveBank(bankDir);
            Check(bank.Load(out int skipped).Count == PatternLibrary.Presets.Count && skipped == 0, "built-in bank entries");
            var bankPattern = new WeavePattern(2, 2, new byte[] {0, 255, 255, 0});
            var savedWeave = bank.SaveNew("بافت آزمایشی", bankPattern); bankPattern.Values[0] = 255;
            var reopenedBank = new WeaveBank(bankDir); var loadedBank = reopenedBank.Load(out skipped);
            var loadedWeave = loadedBank.Single(x => x.Id == savedWeave.Id);
            Check(loadedWeave.Name == "بافت آزمایشی" && loadedWeave.Pattern.Values.SequenceEqual(new byte[] {0,255,255,0}), "bank persistence and copy isolation");
            Expect<ArgumentException>(() => bank.SaveNew("", loadedWeave.Pattern));
            Expect<InvalidDataException>(() => bank.SaveNew("bad", new WeavePattern(2, 1, new byte[] {0, 1})));
            File.WriteAllText(Path.Combine(bankDir, Guid.NewGuid().ToString("N") + ".weave.json"), "invalid");
            Check(reopenedBank.Load(out skipped).Any(x => x.Id == savedWeave.Id) && skipped == 1, "corrupt bank item is skipped without deleting good data");
            Expect<InvalidOperationException>(() => reopenedBank.Delete(loadedBank[0]));
            var bankSession = new WorkflowSession(a.Image); bankSession.ApplySize(3, 2); bankSession.ApplyColors(50);
            for (int i = 0; i < bankSession.Palette!.Colors.Length; i++) bankSession.AssignPattern(i, loadedWeave.Pattern);
            string bankProject = Path.Combine(dir, "bank-project.sam");
            ProjectFile.Save(bankProject, new ProjectState(bankSession, "sample.bmp", "3", "2", "50", "Patterns", false, 1, bankSession.Patterns.Select(_ => (string?)loadedWeave.Name).ToArray()), new[] { bmpPath });
            reopenedBank.Delete(loadedWeave);
            Check(ProjectFile.Load(bankProject).Session.Patterns[0]!.Values.SequenceEqual(new byte[] {0,255,255,0}), "project retains bank weave after deletion");
            Check(reopenedBank.Load(out skipped).All(x => x.Id != savedWeave.Id), "delete only selected user bank item");
            // Every weft contributes one row at a time, with each pattern repeated to its common period.
            var weaveA = new WeavePattern(2, 2, new byte[] { 0, 255, 255, 0 });
            var weaveB = new WeavePattern(3, 1, new byte[] { 255, 0, 0 });
            var weaveC = new WeavePattern(1, 2, new byte[] { 0, 255 });
            var composite2 = CompositeWeave.Combine(new[] { weaveA, weaveB });
            Check(composite2.Width == 6 && composite2.Height == 4 && composite2.Values.SequenceEqual(new byte[] { 0,255,0,255,0,255, 255,0,0,255,0,0, 255,0,255,0,255,0, 255,0,0,255,0,0 }), "two-weft LCM interleave");
            var composite3 = CompositeWeave.Combine(new[] { weaveA, weaveB, weaveC });
            Check(composite3.Width == 6 && composite3.Height == 6 && composite3.Values.Take(18).SequenceEqual(new byte[] { 0,255,0,255,0,255, 255,0,0,255,0,0, 0,0,0,0,0,0 }), "three-weft row ordering");
            Check(CompositeWeave.Combine(CompositeWeave.Split(composite3, 3)).Values.SequenceEqual(composite3.Values), "split and recombine exactly");
            var editedComposite = new WeavePattern(composite3.Width, composite3.Height, (byte[])composite3.Values.Clone()); editedComposite.Values[1] = 0;
            Check(CompositeWeave.Combine(CompositeWeave.Split(editedComposite, 3)).Values.SequenceEqual(editedComposite.Values), "edited result survives splitting and recombination");
            var storedComposite = bank.SaveNew("ترکیبی", editedComposite, new[] { "#FF0000", "#00FF00", "#0000FF" }); var restoredComposite = reopenedBank.Load(out _).Single(x => x.Id == storedComposite.Id).Pattern;
            Check(restoredComposite.Width == editedComposite.Width && restoredComposite.Height == editedComposite.Height && restoredComposite.Values.SequenceEqual(editedComposite.Values), "composite bank persistence");
            Check(restoredComposite.WeftColors!.SequenceEqual(new[] { "#FF0000", "#00FF00", "#0000FF" }), "composite colors survive bank reload");
            var colorProjectSession = new WorkflowSession(a.Image); colorProjectSession.ApplySize(3, 2); colorProjectSession.ApplyColors(50);
            for (int i = 0; i < colorProjectSession.Patterns.Length; i++) colorProjectSession.AssignPattern(i, restoredComposite);
            string colorProject = Path.Combine(dir, "colored.sam");
            ProjectFile.Save(colorProject, new ProjectState(colorProjectSession, "sample.bmp", "3", "2", "50", "Patterns", false, 1, colorProjectSession.Patterns.Select(_ => (string?)"composite").ToArray()), Array.Empty<string>());
            Check(ProjectFile.Load(colorProject).Session.Patterns[0]!.WeftColors!.SequenceEqual(restoredComposite.WeftColors), "composite colors survive SAM v8");
            string colorV7 = Path.Combine(dir, "colored-v7.sam"); File.Copy(colorProject, colorV7);
            using (var zip = ZipFile.Open(colorV7, ZipArchiveMode.Update)) { var coloredManifestEntry = zip.GetEntry("manifest.json")!; string json; using (var r = new StreamReader(coloredManifestEntry.Open())) json = r.ReadToEnd(); coloredManifestEntry.Delete(); using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":7")); }
            Check(ProjectFile.Load(colorV7).Session.Patterns[0]!.WeftColors is null, "SAM v7 still loads without new visual metadata");
            string colorV8 = Path.Combine(dir, "colored-v8.sam"); File.Copy(colorProject, colorV8);
            using (var zip = ZipFile.Open(colorV8, ZipArchiveMode.Update)) { var coloredManifestV8 = zip.GetEntry("manifest.json")!; string json; using (var r = new StreamReader(coloredManifestV8.Open())) json = r.ReadToEnd(); coloredManifestV8.Delete(); using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":8")); }
            Check(ProjectFile.Load(colorV8).Session.Patterns[0]!.WeftColors!.SequenceEqual(restoredComposite.WeftColors), "SAM v8 composite colors remain compatible");

            Check(Math.Abs(YarnGeometry.ToTex(90, 2) - 10) < .0001 && Math.Abs(YarnGeometry.ToTex(100, 1) - 10) < .0001 && Math.Abs(YarnGeometry.ToTex(100, 4) - 10) < .0001 && Math.Abs(YarnGeometry.ToTex(59.0541, 3) - 10) < .0001, "yarn count conversions");
            Check(YarnGeometry.DiameterMm(40, 1) > YarnGeometry.DiameterMm(10, 1) && YarnGeometry.SpacingMm(40) < YarnGeometry.SpacingMm(20), "count and density affect thickness and spacing");
            Expect<ArgumentException>(() => YarnGeometry.ToTex(0, 3)); Expect<ArgumentException>(() => YarnGeometry.SpacingMm(double.NaN));
            Expect<ArgumentException>(() => CompositeWeave.Split(composite3, 4));
            Expect<ArgumentException>(() => CompositeWeave.Combine(Array.Empty<WeavePattern>()));
            Expect<ArgumentException>(() => CompositeWeave.Combine(new[] { new WeavePattern(2, 1, new byte[] { 0, 1 }) }));
            Expect<ArgumentException>(() => CompositeWeave.Combine(new[] { new WeavePattern(4093, 1, new byte[4093]), new WeavePattern(4091, 1, new byte[4091]) }));
            Expect<ArgumentException>(() => CompositeWeave.Combine(new[] { new WeavePattern(int.MaxValue, int.MaxValue, Array.Empty<byte>()) }));
            var compositeWindow = new CompositeWeaveWindow(bank, reopenedBank.Load(out _), false); compositeWindow.Close();
            var weaveEditor = new WeaveEditor(); weaveEditor.Reset(3, 2);
            Check(weaveEditor.IsDirty && weaveEditor.Snapshot().Values.SequenceEqual(Enumerable.Repeat((byte)255, 6)), "blank editor grid and dirty state");
            weaveEditor.SetPattern(new WeavePattern(2, 2, new byte[] {0,255,255,0})); var editorCopy = weaveEditor.Snapshot(); editorCopy.Values[0] = 255;
            Check(weaveEditor.Snapshot().Values[0] == 0 && !weaveEditor.IsDirty, "editor copies selected patterns");
            weaveEditor.Reset(65, 1); Check(weaveEditor.Snapshot().Values.Length == 65, "editor accepts composite wider than 64");
            Expect<ArgumentOutOfRangeException>(() => weaveEditor.Reset(4097, 1));
            Expect<ArgumentOutOfRangeException>(() => weaveEditor.Reset(1024, 1024));
            weaveEditor.Reset(8, 8); weaveEditor.ApplyHelper("NE");
            Check(weaveEditor.Snapshot().Values.Count(v => v == 0) == 8 && weaveEditor.CanUndo, "diagonal helper and undo history");
            var diagonal = weaveEditor.Snapshot().Values; weaveEditor.Undo(); Check(weaveEditor.Snapshot().Values.All(v => v == 255) && weaveEditor.CanRedo, "undo helper");
            weaveEditor.Redo(); Check(weaveEditor.Snapshot().Values.SequenceEqual(diagonal), "redo helper");
            weaveEditor.ApplyHelper("invert"); Check(!weaveEditor.CanRedo && weaveEditor.Snapshot().Values.Count(v => v == 0) == 56, "new edit clears redo");
            weaveEditor.ApplyHelper("plain"); Check(weaveEditor.Snapshot().Values.Count(v => v == 0) == 32, "plain weave helper");
            weaveEditor.MarkSaved(); var savedEditor = weaveEditor.Snapshot(); weaveEditor.ApplyHelper("invert"); weaveEditor.DiscardChanges();
            Check(!weaveEditor.IsDirty && !weaveEditor.CanUndo && weaveEditor.Snapshot().Values.SequenceEqual(savedEditor.Values), "discard restores saved editor state");
            var hit = PreviewHitTest.Find(pipeline.Palette!, 1.5, 1.0, 6, 4);
            Check(hit is { X: 1, Y: 1 } && hit.Value.ColorIndex == pipeline.Palette!.Indices[7], "hover maps scaled image coordinates to palette");
            Check(PreviewHitTest.Find(pipeline.Palette!, 6, 1, 6, 4) is null, "hover excludes outside edge");
            var savedSnapshot = pipeline.Snapshot(); var originalPattern = savedSnapshot.Patterns[0]; pipeline.AssignPattern(0, new WeavePattern(1, 1, new byte[] {255}));
            Check(ReferenceEquals(savedSnapshot.Patterns[0], originalPattern) && !ReferenceEquals(savedSnapshot.Patterns, pipeline.Patterns), "workflow snapshot survives reassignment");
            var rowEditor = new WeaveEditor(); rowEditor.SetPattern(new WeavePattern(4, 4, new byte[] {0,255,255,255, 0,255,255,255, 255,255,255,255, 255,255,255,255}));
            rowEditor.ApplyHelper("twillRight");
            Check(rowEditor.Snapshot().Values.SequenceEqual(new byte[] {0,0,255,255, 0,255,255,0, 255,255,0,0, 255,0,0,255}), "copy first warp upward");
            rowEditor.Undo(); rowEditor.ApplyHelper("twillLeft");
            Check(rowEditor.Snapshot().Values.SequenceEqual(new byte[] {0,255,255,0, 0,0,255,255, 255,0,0,255, 255,255,0,0}), "copy first warp downward");
            rowEditor.ApplyHelper("panama"); Check(rowEditor.Snapshot().Values.SequenceEqual(new byte[] {255,255,0,0, 255,255,0,0, 0,0,255,255, 0,0,255,255}), "four-quadrant Panama");
            rowEditor.Reset(6,2); rowEditor.ApplyHelper("panama"); Check(rowEditor.Snapshot().Values.SequenceEqual(new byte[] {255,255,255,0,0,0, 0,0,0,255,255,255}), "panama fills opposite quadrants on 6x2");
            rowEditor.Reset(2,6); rowEditor.ApplyHelper("panama"); Check(rowEditor.Snapshot().Values.SequenceEqual(new byte[] {255,0,255,0,255,0,0,255,0,255,0,255}), "panama fills opposite quadrants on 2x6");
            rowEditor.Reset(3,2); Expect<ArgumentException>(() => rowEditor.ApplyHelper("panama"));
            Expect<ArgumentException>(() => rowEditor.ApplyHelper("satin"));
            rowEditor.Reset(5,5); rowEditor.ApplyHelper("satin");
            Check(rowEditor.Snapshot().Values.Count(v => v == 0) == 5 && Enumerable.Range(0,5).All(y => rowEditor.Snapshot().Values[y*5 + (y*2)%5] == 0), "five end satin with step two");
            rowEditor.Reset(8,8); rowEditor.ApplyHelper("satin", 1, 1, 8, 3); Check(rowEditor.Snapshot().Values.Count(v => v == 0) == 8, "eight-end satin step three");
            Expect<ArgumentException>(() => rowEditor.ApplyHelper("satin", 1, 1, 8, 2));
            Check(NumberInput.TryInt("۱۲۳", out var persianValue) && persianValue == 123 && NumberInput.TryInt("١٢٣", out var arabicValue) && arabicValue == 123 && NumberInput.TryInt("1۲٣", out var mixedValue) && mixedValue == 123, "all digit forms normalize for numeric controls");
            Check(!NumberInput.TryInt("۱۲x", out _) && !NumberInput.TryInt("۹۹۹۹۹۹۹۹۹۹۹۹۹۹۹۹۹۹۹", out _), "invalid or overflow numbers rejected");
            var ranges = WarpRanges.Summarize(new WarpAnalysis(new[] {1,2,3,4,5,6,7,8}, 1, new double[] {-20,-30,0,10,40,-5,0,90}), 12, 2);
            Check(ranges.LooseCount == 2 && ranges.TightCount == 2 && ranges.Loose[0] == new WarpRange(12,13,20,30) && ranges.Tight[0] == new WarpRange(19,19,90,90) && ranges.Tight[1] == new WarpRange(15,16,10,40), "report exact non-neutral ranges, offsets and percentages");
            Check(WarpRanges.Summarize(new WarpAnalysis(new[] {0,0}, 0, new double[] {0,0}), 0).LooseCount == 0, "balanced warp ranges are empty");
            var thresholdRanges = WarpRanges.Summarize(new WarpAnalysis(new[] {0,0,0,0,0,0}, 1, new double[] {-21,-20,20,20.1,90,-90}), 1, 2, 20);
            Check(thresholdRanges.LooseCount == 2 && thresholdRanges.TightCount == 1 && thresholdRanges.Loose[0].Start == 6 && thresholdRanges.Tight[0].Start == 4 && thresholdRanges.Tight[0].End == 5, "strict 20 percent threshold and ranking");
            var thresholdImage = DesignAnalysis.Heatmap(new WarpAnalysis(new[] {0,0,0,0}, 1, new double[] {-21,-20,20,21}), 1); var thresholdBytes = new byte[16]; thresholdImage.CopyPixels(thresholdBytes, 16, 0);
            Check(thresholdBytes[0] > thresholdBytes[2] && thresholdBytes[4] == thresholdBytes[6] && thresholdBytes[8] == thresholdBytes[10] && thresholdBytes[14] > thresholdBytes[12], "heat strip colors only deviations above 20 percent");
            var analysisPixels = new byte[] {0,255,0, 0,255,0, 0,0,255, 255,0,255};
            var warp = DesignAnalysis.Analyze(analysisPixels, 3, 4);
            Check(warp.Counts.SequenceEqual(new[] {3,2,2}) && Math.Abs(warp.Mean - 7d/3) < 0.00001 && Math.Abs(warp.DeviationPercent[0] - 200d/7) < 0.00001, "warp count, mean and percent deviation");
            Check(DesignAnalysis.Analyze(Enumerable.Repeat((byte)255, 6).ToArray(), 3, 2).DeviationPercent.All(v => v == 0), "zero mean does not divide by zero");
            var verticalFloats = DesignAnalysis.FindFloats(analysisPixels, 3, 4, 2, FloatDirection.Warp);
            var horizontalFloats = DesignAnalysis.FindFloats(analysisPixels, 3, 4, 2, FloatDirection.Weft);
            Check(verticalFloats.Count == 5 && verticalFloats[0] == new FloatRun(0,0,3,true,FloatDirection.Warp), "maximal warp floats including edge");
            Check(horizontalFloats.Count == 1 && horizontalFloats[0] == new FloatRun(0,2,2,true,FloatDirection.Weft), "maximal weft floats");
            Check(DesignAnalysis.FindFloats(analysisPixels, 3, 4, 5, FloatDirection.Warp).Count == 0, "float threshold longer than line");
            var alternating = new byte[] {0,255,0,255};
            Check(DesignAnalysis.FindFloats(alternating, 4, 1, 1, FloatDirection.Weft).Count == 4 && DesignAnalysis.FindFloats(alternating, 4, 1, 2, FloatDirection.Weft).Count == 0, "single-cell runs and no edge wrapping");
            var floatPlan = FloatAutoCorrection.Plan(new[] { new FloatRun(11, 0, 3, true, FloatDirection.Warp), new FloatRun(10, 1, 2, false, FloatDirection.Weft), new FloatRun(7, 0, 3, true, FloatDirection.Weft), new FloatRun(12, 0, 2, true, FloatDirection.Warp) }, 10, 3, 3, new[] {12});
            Check(floatPlan.Points.SequenceEqual(new[] {new PixelPoint(1,1), new PixelPoint(0,1)}) && floatPlan.Skipped == 2, "float centers, even tie and reserved/edge exclusions");
            var autoSession = new WorkflowSession(image); autoSession.ApplySize(3,2); autoSession.ApplyColors(50);
            for (int i = 0; i < autoSession.Patterns.Length; i++) autoSession.AssignPattern(i, new WeavePattern(1,1,new byte[]{0}));
            var autoBefore = autoSession.Snapshot(); autoSession.TogglePixels(new[] {new PixelPoint(1,1), new PixelPoint(0,1), new PixelPoint(1,1)});
            Check(DesignAnalysis.ReadBinary(autoSession.PatternPreview!).SequenceEqual(new byte[]{0,0,0,255,255,0}) && DesignAnalysis.ReadBinary(autoBefore.PatternPreview!).All(v => v == 0), "batch correction toggles unique centers and keeps undo snapshot");
            var autoBytes = DesignAnalysis.ReadBinary(autoSession.PatternPreview!); Expect<ArgumentOutOfRangeException>(() => autoSession.TogglePixels(new[] {new PixelPoint(0,0),new PixelPoint(8,8)}));
            Check(DesignAnalysis.ReadBinary(autoSession.PatternPreview!).SequenceEqual(autoBytes), "invalid batch is atomic");
            string autoFile = Path.Combine(dir,"auto-floats.sam"); ProjectFile.Save(autoFile, new ProjectState(autoSession,"sample.bmp","3","2","50","Floats",false,1,autoSession.Patterns.Select(_ => (string?)"pattern").ToArray()), new[] {bmpPath});
            Check(DesignAnalysis.ReadBinary(ProjectFile.Load(autoFile).Session.PatternPreview!).SequenceEqual(autoBytes), "automatic float corrections survive SAM");
            Check(DesignAnalysis.ReadBinary(autoSession.BasePatternPreview!).All(v => v == 0), "float corrections do not alter previous pattern stage");
            var autoRestored = ProjectFile.Load(autoFile).Session;
            Check(DesignAnalysis.ReadBinary(autoRestored.BasePatternPreview!).All(v => v == 0) && DesignAnalysis.ReadBinary(autoRestored.PatternPreview!).SequenceEqual(autoBytes), "SAM reconstructs distinct base and corrected stage previews");
            Check(WarpDisplay.Deviation(0, false) == "متعادل" && !WarpDisplay.Deviation(-4, true).Contains("tightness") && WarpDisplay.Percentage(.001) == "<0.01%", "balanced and nonzero warp labels");
            Check(PositionNumbers.ToStored("۱") == "0" && PositionNumbers.ToStored("۲۰") == "19" && PositionNumbers.ToDisplay("0") == "1" && PositionNumbers.ToStored("۰") == "-1", "one-based UI maps to zero-based storage without an empty first hook");
            Check(PositionNumbers.ListToStored("۱،۳") == "0,2" && PositionNumbers.ListToDisplay("0,2") == "1,3", "legacy reserved hooks use one-based UI");
            var beforeWeft = MachineComposer.BeforeWeft(new MachineSetup(LeftWidth:"1", RightWidth:"1", LeftPattern:new WeavePattern(1,1,new byte[]{0}), RightPattern:new WeavePattern(1,1,new byte[]{255}), BoxEnabled:true, AbsoluteLayout:true, TotalHooks:"30", DesignStart:"20", WeftStart:"1", WeftCount:"3"));
            var earlyMap = MachineComposer.Compose(image, beforeWeft);
            Check(earlyMap.Image.PixelWidth == 5 && earlyMap.DesignStart == 1 && earlyMap.SignalHooks.Length == 0, "pre-weft stages exclude later absolute layout and signal columns");
            var simSettings = new SimulationSettings(1, 0, "#۱۲3ABC", "#AABBCC", 2, 75);
            var sim = FabricSimulation.Render(image, simSettings);
            Check(sim.PixelWidth == 144 && sim.PixelHeight == 96 && sim.IsFrozen && DesignAnalysis.ReadBinary(image).SequenceEqual(pixels), "simulation uses high-resolution fibers, is immutable and leaves machine bitmap unchanged");
            var capSource = BitmapSource.Create(80,1,96,96,PixelFormats.Gray8,null,new byte[80],80); capSource.Freeze();
            var cappedPreview = FabricSimulation.Render(capSource, new SimulationSettings(Mode:0,RepeatX:16));
            Check(Math.Max(cappedPreview.PixelWidth,cappedPreview.PixelHeight)==FabricSimulation.MaxPreviewDimension, "oversized textile previews obey the 2400-pixel render bound");
            Expect<ArgumentException>(() => FabricSimulation.Render(image, simSettings with { WarpColor = "bad" }));
            string simFile = Path.Combine(dir, "simulation.sam");
            ProjectFile.Save(simFile, new ProjectState(autoSession,"sample.bmp","3","2","50","Simulation",false,1,autoSession.Patterns.Select(_ => (string?)"pattern").ToArray(), Simulation:simSettings), Array.Empty<string>());
            var simLoaded = ProjectFile.Load(simFile); Check(simLoaded.Stage == "Simulation" && simLoaded.Simulation == simSettings, "SAM v7 simulation settings round trip");
            var weftCount = new WeftSettings(BoxEnabled:true, WeftCount:"3", Sequence:"3,1,2");
            Check(FabricSimulation.WeftIds(weftCount).SequenceEqual(new[]{"1","2","3"}), "simulation defines one yarn per applied weft");
            var flat = FabricSimulation.Render(image, simSettings with { Mode = 0 }); var relief = FabricSimulation.Render(image, simSettings with { Mode = 1 });
            var flatBytes = new byte[flat.PixelWidth * flat.PixelHeight * 4]; var reliefBytes = new byte[flatBytes.Length]; flat.CopyPixels(flatBytes, flat.PixelWidth * 4, 0); relief.CopyPixels(reliefBytes, relief.PixelWidth * 4, 0);
            Check(!flatBytes.SequenceEqual(reliefBytes), "flat and relief rendering are distinct");
            Check(FabricSimulation.WarpOnTop(new byte[]{0,255}, 2, 0, 0, 0) == false && FabricSimulation.WarpOnTop(new byte[]{0,255}, 2, 1, 0, 0), "black places weft on top and white places warp on top");
            Check(Enumerable.Range(0,8).Select(x=>FabricSimulation.WarpOnTop(Array.Empty<byte>(),1,x,0,2)).SequenceEqual(new[]{true,true,false,false,true,true,false,false}), "twill preview uses a balanced two-over, two-under diagonal repeat");
            var referencePreset = FabricSimulation.CreateReferencePreset(simSettings, new[]{"1","2"}); FabricSimulation.Validate(referencePreset);
            Check(referencePreset.WarpColor==FabricSimulation.ReferenceWarpColor && referencePreset.Weave==1 && referencePreset.Mode==1 && referencePreset.Wefts!.Length==2 && referencePreset.Wefts.All(y=>y.Color==FabricSimulation.ReferenceWeftColor && y.Yarn==2), "reference preset configures red warp, ivory cotton weft, and textured plain weave");
            var structure = new SimulationSettings(WarpColor:"#CC0000", WeftColor:"#00AA00", Mode:0, WarpCount:"30", WarpDensity:"40", WeftDensity:"40");
            var oneCross = BitmapSource.Create(1,1,96,96,PixelFormats.Gray8,null,new byte[]{0},1); oneCross.Freeze();
            byte[] View(SimulationSettings value) { var im = FabricSimulation.Render(oneCross, value); var bytes = new byte[im.PixelWidth * im.PixelHeight * 4]; im.CopyPixels(bytes, im.PixelWidth * 4, 0); return bytes; }
            var thick = View(structure); var thin = View(structure with { WarpCount="5" });
            Check(!thick.SequenceEqual(thin), "warp yarn count changes rendered width");
            Check(!thick.SequenceEqual(View(structure with { Wefts = new[]{new SimulatedYarn("1",0,"#00AA00","5")} })), "weft yarn count changes rendered width");
            Check(!thick.SequenceEqual(View(structure with { MaterialDensity="2" })), "effective density changes rendered diameter");
            var normalOne=FabricSimulation.Render(oneCross,structure);var repeatedOne=FabricSimulation.Render(oneCross,structure with {RepeatX=2,RepeatY=3});
            Check(repeatedOne.PixelWidth==normalOne.PixelWidth*2 && repeatedOne.PixelHeight==normalOne.PixelHeight*3,"2D simulation uses bounded direct repeat without modifying source");
            var rearPixels=View(structure with {ReverseSide=true});var frontPixels=View(structure);Check(!frontPixels.SequenceEqual(rearPixels),"front and reverse preview use different over-under crossings");
            Expect<ArgumentException>(()=>FabricSimulation.Validate(structure with {RepeatX=17}));
            var defaultSim=System.Text.Json.JsonSerializer.Deserialize<SimulationSettings>("{}");Check(defaultSim!.RepeatX==1 && defaultSim.RepeatY==1 && !defaultSim.ReverseSide,"older simulation settings get compatible defaults");
            var differentSpacing = FabricSimulation.Render(image, structure with { WarpDensity="20", WeftDensity="40" });
            Check(differentSpacing.PixelWidth == 288 && differentSpacing.PixelHeight == 96, "fabric aspect ratio follows physical warp and weft spacing at fiber-preview resolution");
            var noGap = View(structure with { WarpDensity="50", WeftDensity="50" }); var moreGap = View(structure with { WarpDensity="20", WeftDensity="20" });
            int White(byte[] b) => Enumerable.Range(0,b.Length/4).Count(i => b[i*4] >= 230 && b[i*4+1] >= 230 && b[i*4+2] >= 230);
            Check(White(moreGap) > White(noGap), "lower thread density creates visible openings");
            var crossingMap = BitmapSource.Create(2,1,96,96,PixelFormats.Gray8,null,new byte[]{0,255},2); var crossing = FabricSimulation.Render(crossingMap, structure); var crossingBytes = new byte[crossing.PixelWidth * crossing.PixelHeight * 4]; crossing.CopyPixels(crossingBytes, crossing.PixelWidth * 4, 0);
            int weftPixel = (24 * crossing.PixelWidth + 24) * 4, warpPixel = (24 * crossing.PixelWidth + 72) * 4;
            Check(crossingBytes[weftPixel+1] > crossingBytes[weftPixel+2] && crossingBytes[warpPixel+2] > crossingBytes[warpPixel+1], "normal simulation preserves the map's black-weft and white-warp crossings");
            int nearJoin = (24 * crossing.PixelWidth + 47) * 4; Check(crossingBytes[nearJoin+1] < crossingBytes[weftPixel+1], "weft softly darkens approaching an overlying warp");
            Check(Math.Abs(FabricSimulation.Number("۱٫۵") - 1.5) < .001, "Persian decimal input");
            Expect<ArgumentException>(() => FabricSimulation.Validate(structure with { WarpDensity="0" }));
            Expect<ArgumentException>(() => FabricSimulation.Validate(structure with { Wefts = new[]{new SimulatedYarn("1",0,"#00AA00","0")} }));
            Expect<ArgumentException>(() => FabricSimulation.Validate(simSettings with { Mode = 3 }));
            var samplePixels = new byte[128 * 64]; for (int y = 0; y < 64; y++) for (int x = 0; x < 128; x++) samplePixels[y * 128 + x] = x < 64 ? (byte)0 : (byte)255;
            var sampleImage = BitmapSource.Create(128, 64, 96, 96, PixelFormats.Gray8, null, samplePixels, 128); sampleImage.Freeze();
            var sampleRows = Enumerable.Range(0,64).Select(y => y < 32 ? "1" : "2").ToArray(); var overview = FabricOverview.Create(sampleImage, sampleRows, 0); var overviewPixels = DesignAnalysis.ReadBinary(overview.Image);
            Check(overview.Image.PixelWidth == 32 && overview.Image.PixelHeight == 32 && overview.ScaleX == 4 && overview.ScaleY == 2 && overviewPixels[0] == 0 && overviewPixels[31] == 255 && overview.RowWefts[0] == "1" && overview.RowWefts[^1] == "2", "3D samples full extent with representative applied weft rows");
            Expect<ArgumentException>(() => FabricOverview.Create(sampleImage, new[] { "1" }, 0));
            var v10Settings = simSettings with { Mode = 2 }; string v10File = Path.Combine(dir, "sim-v10.sam");
            ProjectFile.Save(v10File, new ProjectState(autoSession,"sample.bmp","3","2","50","Simulation",false,1,autoSession.Patterns.Select(_ => (string?)"pattern").ToArray(), Simulation:v10Settings), Array.Empty<string>());
            Check(ProjectFile.Load(v10File).Simulation!.Mode == 2, "SAM v10 preserves simulation mode");
            using (var zip = ZipFile.Open(v10File, ZipArchiveMode.Update)) { var old = zip.GetEntry("manifest.json")!; string json; using (var r = new StreamReader(old.Open())) json = r.ReadToEnd(); old.Delete(); using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":9")); }
            Check(ProjectFile.Load(v10File).Simulation!.Mode == 1, "SAM v9 defaults to the legacy relief appearance");
            var multiSettings = simSettings with { WarpCount = "۲۰", WarpUnit = 3, WarpDensity = "۳۵", WeftDensity = "۲۵", MaterialDensity = "۰٫۸", Wefts = new[] { new SimulatedYarn("1", 1, "#FF0000", "40", 0), new SimulatedYarn("2", 2, "#00FF00", "30", 3), new SimulatedYarn("3", 0, "#0000FF", "150", 1) } };
            var whiteMap = BitmapSource.Create(1, 2, 96, 96, PixelFormats.Gray8, null, new byte[]{255,255}, 1);
            var blackMap = BitmapSource.Create(1, 2, 96, 96, PixelFormats.Gray8, null, new byte[]{0,0}, 1);
            var multiImage = FabricSimulation.Render(blackMap, multiSettings with { Weave = 0 }, new[]{"1","2"});
            var simColors = new byte[multiImage.PixelWidth * multiImage.PixelHeight * 4]; multiImage.CopyPixels(simColors, multiImage.PixelWidth * 4, 0);
            int redIndex = ((multiImage.PixelHeight / 4) * multiImage.PixelWidth + multiImage.PixelWidth / 2) * 4, greenIndex = ((multiImage.PixelHeight * 3 / 4) * multiImage.PixelWidth + multiImage.PixelWidth / 2) * 4;
            Check(simColors[redIndex+2] > simColors[redIndex+1] && simColors[greenIndex+1] > simColors[greenIndex+2], "applied row sequence chooses the corresponding weft color");
            string multiFile = Path.Combine(dir, "multi-weft.sam");
            ProjectFile.Save(multiFile, new ProjectState(autoSession,"sample.bmp","3","2","50","Simulation",false,1,autoSession.Patterns.Select(_ => (string?)"pattern").ToArray(), Simulation:multiSettings), Array.Empty<string>());
            var multiRestored = ProjectFile.Load(multiFile); Check(multiRestored.Simulation!.Wefts!.SequenceEqual(multiSettings.Wefts!) && multiRestored.Simulation.WarpCount == "۲۰" && multiRestored.Simulation.WarpDensity == "۳۵" && multiRestored.Simulation.MaterialDensity == "۰٫۸", "per-weft counts and fabric parameters survive SAM v11");
            string simV10 = Path.Combine(dir, "legacy-no-geometry.sam"); File.Copy(multiFile, simV10);
            using (var zip = ZipFile.Open(simV10, ZipArchiveMode.Update))
            {
                var old = zip.GetEntry("manifest.json")!; string json; using (var r = new StreamReader(old.Open())) json = r.ReadToEnd(); old.Delete();
                var root = System.Text.Json.Nodes.JsonNode.Parse(json)!; root["Version"] = 10; var simulation = root["Simulation"]!;
                foreach (string field in new[]{"WarpCount", "WarpUnit", "WarpDensity", "WeftDensity", "MaterialDensity"}) ((System.Text.Json.Nodes.JsonObject)simulation).Remove(field);
                foreach (var item in simulation["Wefts"]!.AsArray()) { ((System.Text.Json.Nodes.JsonObject)item!).Remove("Count"); ((System.Text.Json.Nodes.JsonObject)item!).Remove("Unit"); }
                using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open()); writer.Write(root.ToJsonString());
            }
            var legacySimulation = ProjectFile.Load(simV10).Simulation!; Check(legacySimulation.WarpCount == "30" && legacySimulation.WarpDensity == "40" && legacySimulation.Wefts![0].Count == "30" && legacySimulation.Mode == multiSettings.Mode, "SAM v10 without geometry loads safe defaults");
            string simV6 = Path.Combine(dir, "simulation-v6.sam"); File.Copy(multiFile, simV6);
            using (var zip = ZipFile.Open(simV6, ZipArchiveMode.Update))
            {
                var manifest = zip.GetEntry("manifest.json")!; string json; using (var reader = new StreamReader(manifest.Open())) json = reader.ReadToEnd();
                manifest.Delete(); var replacement = zip.CreateEntry("manifest.json"); using var writer = new StreamWriter(replacement.Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":6"));
            }
            Check(ProjectFile.Load(simV6).Simulation!.Wefts is null, "SAM v6 uses its original single-weft fallback");
            var invalidPosition = new MachineSetup(BoxEnabled:true, AbsoluteLayout:true, DesignStart:"3", WeftStart:PositionNumbers.ToStored("0"), WeftCount:"1"); Expect<ArgumentException>(() => MachineComposer.Compose(image, invalidPosition));
            var firstHook = MachineComposer.Compose(image, invalidPosition with { WeftStart = PositionNumbers.ToStored("1") });
            Check(firstHook.SignalHooks.SequenceEqual(new[]{0}) && DesignAnalysis.ReadBinary(firstHook.Image)[0] == 0, "weft one occupies the first physical hook");
            Check(PreviewViewport.ZoomOffset(100, 50, 2) == 150 && PreviewViewport.PanOffset(120, 40, 70) == 90 && PreviewViewport.PanOffset(1, 0, 20) == 0, "anchored zoom and pan geometry");
            byte beforeToggle = DesignAnalysis.ReadBinary(bankSession.PatternPreview!)[0];
            var historySnapshot = bankSession.Snapshot(); bankSession.TogglePixel(0,0);
            Check(DesignAnalysis.ReadBinary(bankSession.PatternPreview!)[0] != beforeToggle && DesignAnalysis.ReadBinary(historySnapshot.PatternPreview!)[0] == beforeToggle, "edited pixel and history snapshot are independent");
            var changedPixel = DesignAnalysis.ReadBinary(bankSession.PatternPreview!)[0];
            var info = new DesignMetadata("طراح نمونه", "پارچه", "شرح طرح");
            string editedPath = Path.Combine(dir,"edited.sam");
            ProjectFile.Save(editedPath, new ProjectState(bankSession, "sample.bmp", "3", "2", "50", "Floats", false, 1, bankSession.Patterns.Select(_ => (string?)"pattern").ToArray(), null, info), new[] {bmpPath});
            var edited = ProjectFile.Load(editedPath);
            Check(edited.Metadata == info && edited.Stage == "Floats" && DesignAnalysis.ReadBinary(edited.Session.PatternPreview!)[0] == changedPixel, "SAM metadata and edited pixel round-trip");
            bankSession.AssignPattern(0, new WeavePattern(1,1,new byte[]{255}));
            Check(DesignAnalysis.ReadBinary(bankSession.PatternPreview!)[0] == changedPixel, "individual edits survive weave reassignment");
            string editedImage = Path.Combine(dir,"edited.bmp"); ImageExporter.Save(edited.Session.PatternPreview!, editedImage, false, new[] {bmpPath});
            Check(DesignAnalysis.ReadBinary(ImageLoader.Load(editedImage, 0).Image)[0] == changedPixel, "edited pixel exported to bitmap");
            string editedMachine = Path.Combine(dir, "edited.jc5"); Jc5Codec.Save(edited.Session.PatternPreview!, editedMachine, new[] {bmpPath});
            Check(DesignAnalysis.ReadBinary(Jc5Codec.Load(editedMachine)).SequenceEqual(DesignAnalysis.ReadBinary(edited.Session.PatternPreview!)), "edited pixels exported to JC5");
            var edgeLeft = new WeavePattern(2, 2, new byte[] {0,255,255,0}); var edgeRight = new WeavePattern(1,1,new byte[] {0});
            var setup = new MachineSetup("2", "1", edgeLeft, edgeRight, "left", "right", true, 1, "2", "۱=۱۰\n۲=۰۱", "۱،۲");
            var machineMap = MachineComposer.Compose(image, setup);
            Check(machineMap.Image.PixelWidth == 8 && machineMap.SignalHooks.SequenceEqual(new[] {6,7}) && machineMap.RowWefts.SequenceEqual(new[] {"1","2"}), "selvedge and configurable box motion dimensions and sequence");
            Check(DesignAnalysis.ReadBinary(machineMap.Image).SequenceEqual(new byte[] {0,255,0,255,255,0,0,255, 255,0,255,0,0,0,255,0}), "independent expected logical hook pixels");
            var encodedMachine = Jc5Codec.Encode(machineMap.Image, "test.jc5");
            Check(DesignAnalysis.ReadBinary(Jc5Codec.Decode(encodedMachine)).SequenceEqual(DesignAnalysis.ReadBinary(machineMap.Image)), "selvedge and signals survive JC5 encoding");
            var bottomMap = MachineComposer.Compose(image, setup with { StartFromBottom = true });
            Check(bottomMap.RowWefts.SequenceEqual(new[] {"2","1"}) && DesignAnalysis.ReadBinary(bottomMap.Image)[6] == 255, "weft sequence origin selectable");
            var reservedMap = MachineComposer.Compose(image, setup with { BoxPlacement = 2, BoxHooks = "0,5" });
            Check(reservedMap.SignalHooks.SequenceEqual(new[] {0,5}) && reservedMap.Image.PixelWidth == 6, "reserved existing hooks do not expand width");
            Expect<ArgumentException>(() => MachineComposer.Compose(image, setup with { LeftPattern = null }));
            Expect<ArgumentException>(() => MachineComposer.Compose(image, setup with { BoxPlacement = 2, BoxHooks = "0,0" }));
            Expect<ArgumentException>(() => MachineComposer.Compose(image, setup with { BoxCodes = "1=1" }));
            Expect<ArgumentException>(() => MachineComposer.Compose(image, setup with { Sequence = "99" }));
            Expect<ArgumentException>(() => MachineComposer.Compose(image, setup with { LeftWidth = "4000000" }));
            var absolute = new MachineSetup("8", "2", edgeLeft, edgeRight, "left", "right", true, AbsoluteLayout: true, TotalHooks: "30", DesignStart: "20", WeftStart: "1", WeftCount: "3");
            var positioned = MachineComposer.Compose(image, absolute); var positionedPixels = DesignAnalysis.ReadBinary(positioned.Image);
            Check(positioned.DesignStart == 20 && positioned.FabricStart == 12 && positioned.FabricWidth == 13, "absolute composite fabric geometry");
            var fabricMap = CompositionView.Fabric(positioned); Check(fabricMap.PixelWidth == 13 && DesignAnalysis.ReadBinary(fabricMap)[0] == 0, "fabric crop includes selvedges but excludes signals and padding");
            var redSource = BitmapSource.Create(3, 2, 96, 96, PixelFormats.Bgra32, null, pixels.SelectMany(v => v == 0 ? new byte[] {0,0,255,255} : new byte[] {255,255,255,255}).ToArray(), 12);
            Check(DesignAnalysis.ReadBinary(MachineComposer.Compose(redSource, absolute, true).Image).SequenceEqual(positionedPixels), "red-white input composes same signal and selvedge bits");
            Expect<InvalidDataException>(() => MachineComposer.Compose(redSource, absolute, false));
            var redView = CompositionView.RedPreview(positioned.Image); var redBytes = new byte[30 * 2 * 4]; redView.CopyPixels(redBytes, 30 * 4, 0);
            Check(redBytes[4] == 0 && redBytes[5] == 0 && redBytes[6] == 255 && redBytes[7] == 255 && redBytes[0] == 255, "red preview marks active weft while preserving white");
            Check(DesignAnalysis.ReadBinary(Jc5Codec.Decode(Jc5Codec.Encode(positioned.Image, "test.jc5"))).SequenceEqual(positionedPixels), "red preview leaves machine bits unchanged");
            var fabricStats = DesignAnalysis.Analyze(DesignAnalysis.ReadBinary(fabricMap), fabricMap.PixelWidth, fabricMap.PixelHeight); var extremes = CompositionView.Extremes(fabricStats, 0, fabricMap.PixelWidth);
            Check(extremes.Looseness >= 0 && extremes.Tightness >= 0, "bounded relative percentage extremes");
            Check(positioned.Image.PixelWidth == 30 && positioned.SignalHooks.SequenceEqual(new[] {1,2,3}), "absolute total and weft columns");
            Check(positionedPixels[0] == 255 && positionedPixels[1] == 0 && positionedPixels[2] == 255 && positionedPixels[3] == 255 && positionedPixels.Skip(4).Take(8).All(v => v == 255), "first one-hot weft and white gap");
            Check(positionedPixels[12] == 0 && positionedPixels[19] == 255 && positionedPixels[20] == 0 && positionedPixels[21] == 255 && positionedPixels[23] == 0 && positionedPixels.Skip(25).Take(5).All(v => v == 255), "left edge at 12–19, design at 20 and white trailing hooks");
            Check(positionedPixels[30+2] == 0 && positionedPixels[30+1] == 255, "second row selects second weft");
            Expect<ArgumentException>(() => MachineComposer.Compose(image, absolute with { WeftStart = "10" }));
            Expect<ArgumentException>(() => MachineComposer.Compose(image, absolute with { TotalHooks = "24" }));
            Check(MachineComposer.ParseNumericSequence("۱۲ 3.۴،10;۲").SequenceEqual(new[] { "12", "3", "4", "10", "2" }), "numeric weft sequence handles arbitrary separators and multi-digit Persian values");
            var separated = MachineComposer.Compose(image, absolute with { WeftCount = "12", DesignStart = "23", Sequence = "۱۲ 3.۴،10" });
            Check(separated.RowWefts.SequenceEqual(new[] { "12", "3" }), "absolute placement uses separated multi-digit sequence");
            var draft = WeftSettings.FromMachine(absolute) with { WeftStart = "۱۰", WeftCount = "۳", Sequence = "۱،۲،۳" };
            Check(absolute.WeftStart == "1" && draft.ApplyTo(absolute).WeftStart == "۱۰", "weft draft does not mutate applied settings");
            Expect<ArgumentException>(() => MachineComposer.Compose(image, draft.ApplyTo(absolute)));
            Check(DesignAnalysis.ReadBinary(MachineComposer.Compose(image, absolute).Image).SequenceEqual(positionedPixels), "failed draft cannot alter applied output");
            var draftFile = Path.Combine(dir, "draft.sam");
            ProjectFile.Save(draftFile, new ProjectState(bankSession,"sample.bmp","۳","۲","۵۰","Weft",false,1,bankSession.Patterns.Select(_ => (string?)"pattern").ToArray(),null,null,absolute,draft), new[] {bmpPath});
            var draftLoaded = ProjectFile.Load(draftFile); Check(draftLoaded.Machine!.WeftStart == "1" && draftLoaded.DraftWeft == draft && draftLoaded.WidthInput == "۳", "SAM persists applied settings and Persian draft independently");
            var stripMap = MachineComposer.Compose(image, new MachineSetup(AbsoluteLayout:true, TotalHooks:"7", DesignStart:"2"));
            var strip = CompositionView.HeatStrip(new WarpAnalysis(new[] {0,1,2},1,new double[] {-100,0,100}), stripMap); var stripBytes = new byte[28]; strip.CopyPixels(stripBytes, 28, 0);
            Check(strip.PixelWidth == 7 && strip.PixelHeight == 1 && stripBytes[0] == 120 && stripBytes[8] == 240 && stripBytes[10] == 70 && stripBytes[12] == 240 && stripBytes[16] == 70 && stripBytes[18] == 240 && stripBytes[24] == 120, "heat strip colors, fabric alignment and excluded padding");
            var absoluteFile = Path.Combine(dir,"positioned.sam"); ProjectFile.Save(absoluteFile, new ProjectState(bankSession,"sample.bmp","3","2","50","Weft",false,1,bankSession.Patterns.Select(_ => (string?)"pattern").ToArray(),null,null,absolute), new[] {bmpPath});
            var absoluteLoaded = ProjectFile.Load(absoluteFile).Machine!; Check(absoluteLoaded.AbsoluteLayout && absoluteLoaded.TotalHooks == "30" && absoluteLoaded.WeftStart == "1" && DesignAnalysis.ReadBinary(MachineComposer.Compose(image, absoluteLoaded).Image).SequenceEqual(positionedPixels), "absolute layout persists and reproduces map");
            var v4File = Path.Combine(dir, "legacy-v4.sam"); File.Copy(absoluteFile, v4File);
            using (var zip = ZipFile.Open(v4File, ZipArchiveMode.Update))
            {
                var item = zip.GetEntry("manifest.json")!; string json; using (var reader = new StreamReader(item.Open())) json = reader.ReadToEnd();
                item.Delete(); var replacement = zip.CreateEntry("manifest.json"); using var writer = new StreamWriter(replacement.Open()); writer.Write(json.Replace("\"Version\":14", "\"Version\":4"));
            }
            var oldV4 = ProjectFile.Load(v4File); Check(oldV4.DraftWeft is null && oldV4.Machine!.AbsoluteLayout && DesignAnalysis.ReadBinary(MachineComposer.Compose(image, oldV4.Machine).Image).SequenceEqual(positionedPixels), "SAM v4 absolute settings remain applied");
            var composedState = new ProjectState(bankSession,"sample.bmp","3","2","50","Machine",false,1,bankSession.Patterns.Select(_ => (string?)"pattern").ToArray(),null,null,setup);
            string machineProject = Path.Combine(dir,"machine-setup.sam"); ProjectFile.Save(machineProject, composedState, new[] {bmpPath});
            var restoredSetup = ProjectFile.Load(machineProject).Machine!;
            Check(restoredSetup.LeftPattern!.Values.SequenceEqual(edgeLeft.Values) && restoredSetup.RightPattern!.Values.SequenceEqual(edgeRight.Values) && restoredSetup.BoxCodes == setup.BoxCodes, "SAM embeds both selvedges and signal setup");
            Check(DesignAnalysis.ReadBinary(MachineComposer.Compose(image, restoredSetup).Image).SequenceEqual(DesignAnalysis.ReadBinary(machineMap.Image)), "restored machine setup produces identical map");
            Check(ProjectSavePolicy.RequiresDialog(null, false) && !ProjectSavePolicy.RequiresDialog("project.sam", false) && ProjectSavePolicy.RequiresDialog("project.sam", true), "save existing vs save as policy");
            var entry = new PaletteEntry(); entry.Assign("weave.bmp", new WeavePattern(2, 1, new byte[] { 0, 255 }));
            var thumbnail = new byte[2]; entry.PatternPreview!.CopyPixels(thumbnail, 2, 0);
            Check(entry.PatternLabel == "weave.bmp" && thumbnail.SequenceEqual(new byte[] {0, 255}) && entry.PatternGridPreview is not null && entry.PatternSize == "2 × 1", "pattern thumbnail, grid and dimensions");
            Expect<ArgumentOutOfRangeException>(() => pipeline.ApplySize(0, 4));
            Check(pipeline.CanSave, "failed size stage preserves committed work");
            pipeline.ApplyColors(1);
            Check(!pipeline.CanSave && pipeline.Patterns.Length == 1, "color changes clear downstream patterns");
            pipeline.ApplySize(3, 2);
            Check(pipeline.Palette is null && pipeline.PatternPreview is null, "size changes clear downstream stages");
            var prepared = DesignProcessor.Prepare(b.Image, 6, 4, 50);
            Check(prepared.Width == 6 && prepared.Height == 4 && prepared.SourceColorCount == 2 && prepared.Colors.Length == 2, "resize and exact palette");
            Check(prepared.Indices[0] == prepared.Indices[1] && prepared.Indices[0] != prepared.Indices[2], "nearest neighbor geometry");
            var black = new WeavePattern(2, 1, new byte[] { 0, 255 });
            var white = new WeavePattern(1, 1, new byte[] { 255 });
            var output = DesignProcessor.Render(prepared, new WeavePattern?[] { black, white });
            var actual = new byte[6 * 4 * 4]; output.CopyPixels(actual, 24, 0);
            Check(actual[0] == 0 && actual[4] == 255 && actual[8] == 255, "pattern tiled in global coordinates");
            var many = new byte[100 * 4];
            for (int i = 0; i < 100; i++) { many[i * 4] = (byte)(i * 2); many[i * 4 + 1] = (byte)i; many[i * 4 + 2] = (byte)(i * 2); many[i * 4 + 3] = 255; }
            var manyImage = BitmapSource.Create(10, 10, 96, 96, PixelFormats.Bgra32, null, many, 40);
            var reduced = DesignProcessor.Prepare(manyImage, 10, 10, 50);
            Check(reduced.SourceColorCount == 100 && reduced.Colors.Length <= 50, "automatic reduction to <=50");
            var rgb256 = Enumerable.Range(0,256).SelectMany(i => new byte[] { (byte)i, (byte)(255-i), (byte)(i ^ 93), 255 }).ToArray();
            var indexedInput = BitmapSource.Create(256,1,96,96,PixelFormats.Bgra32,null,rgb256,1024); indexedInput.Freeze(); var indexedSession = new WorkflowSession(indexedInput); indexedSession.ApplySize(256,1); indexedSession.ApplyColors(256);
            Check(indexedSession.Palette!.Colors.Length == 256 && indexedSession.ColorPreview!.Format == PixelFormats.Indexed8, "initial indexed 8-bit palette includes 256 colors");
            var indexedPixels = new byte[rgb256.Length]; new FormatConvertedBitmap(indexedSession.ColorPreview, PixelFormats.Bgra32, null, 0).CopyPixels(indexedPixels,1024,0); Check(indexedPixels.SequenceEqual(rgb256), "initial indexed preview preserves every original color");
            var lockedSession = indexedSession.Snapshot(); lockedSession.SetColorLock(255,true); int lockedRgb = lockedSession.Palette!.Colors[255]; int lockedPixel = Array.IndexOf(lockedSession.Palette.Indices, (byte)255); var lockSnapshot = lockedSession.Snapshot();
            lockedSession.SetColorLock(0,true); Expect<ArgumentException>(() => lockedSession.ApplyColors(1)); Check(lockedSession.Palette!.Colors.Length == 256, "limit below locked count leaves palette unchanged");
            lockedSession.SetColorLock(0,false); lockedSession.ApplyColors(2); Check(lockedSession.Palette!.Colors.Contains(lockedRgb) && lockedSession.LockedColors.Count(x=>x) == 1 && lockedSession.Palette.Colors[lockedSession.Palette.Indices[lockedPixel]] == lockedRgb, "locked RGB and its pixels survive reduction");
            int lockedIndex = Array.IndexOf(lockedSession.Palette.Colors, lockedRgb); Expect<ArgumentException>(() => lockedSession.RemoveColors(new[]{lockedIndex}));
            string lockedPath = Path.Combine(dir,"locked.sam"); ProjectFile.Save(lockedPath,new ProjectState(lockedSession,"256.bmp","256","1","2","Colors",false,1,new string?[lockedSession.Patterns.Length]),Array.Empty<string>());
            var lockedRestored = ProjectFile.Load(lockedPath).Session; Check(lockedRestored.LockedColors.SequenceEqual(lockedSession.LockedColors) && lockSnapshot.LockedColors[255] && !lockSnapshot.LockedColors[0], "SAM and undo snapshot preserve locks independently");
            indexedSession.AssignPatterns(Enumerable.Range(0,256).Select(_ => new WeavePattern(1,1,new byte[]{0})).ToArray()); indexedSession.TogglePixel(0,0);
            string indexedPath = Path.Combine(dir,"indexed256.sam"); ProjectFile.Save(indexedPath,new ProjectState(indexedSession,"256.bmp","256","1","256","Patterns",false,5,Enumerable.Repeat<string?>("pattern",256).ToArray(), Machine:setup),Array.Empty<string>());
            var indexedLoaded = ProjectFile.Load(indexedPath); Check(indexedLoaded.MachineFormatIndex == 5 && indexedLoaded.Session.Palette!.Colors.Length == 256 && indexedLoaded.Session.Patterns.All(p => p is not null), "256 assigned patterns and Bonas JC5 profile survive SAM");
            var adaptiveInputBytes = new List<byte>(); for (int i=0;i<300;i++) for (int repeat=0;repeat<2;repeat++) adaptiveInputBytes.AddRange(new byte[]{80,(byte)(80+i/32),(byte)(80+i%32),255}); adaptiveInputBytes.AddRange(new byte[]{255,0,0,255});
            var adaptiveInput = BitmapSource.Create(601,1,96,96,PixelFormats.Bgra32,null,adaptiveInputBytes.ToArray(),601*4); var adaptive = DesignProcessor.Prepare(adaptiveInput,601,1,256);
            Check(adaptive.SourceColorCount == 301 && adaptive.Colors.Length <= 256 && adaptive.Colors.Contains(0x0000FF), "adaptive palette preserves a small visually distinct region");
            var allReduced = DesignProcessor.Prepare(indexedInput,256,1,17);
            for (int i=0;i<256;i++) { int rgb = (rgb256[4*i+2]<<16)|(rgb256[4*i+1]<<8)|rgb256[4*i]; int Distance(int c) { int r=((rgb>>16)&255)-((c>>16)&255), g=((rgb>>8)&255)-((c>>8)&255), bl=(rgb&255)-(c&255); return r*r+g*g+bl*bl; } int expected = Enumerable.Range(0,allReduced.Colors.Length).OrderBy(k => Distance(allReduced.Colors[k])).ThenBy(k => k).First(); Check(allReduced.Indices[i] == expected, "palette acceleration equals brute-force nearest color"); }

            var fiftyImage = BitmapSource.Create(50, 1, 96, 96, PixelFormats.Bgra32, null, many.Take(200).ToArray(), 200);
            var fullProject = new WorkflowSession(fiftyImage); fullProject.ApplySize(50,1); fullProject.ApplyColors(50);
            Check(fullProject.Palette!.Colors.Length == 50, "maximum palette fixture");
            for (int i = 0; i < 50; i++) fullProject.AssignPattern(i, new WeavePattern(1,1,new byte[] {0}));
            fullProject.TogglePixel(0,0); string fullProjectPath = Path.Combine(dir,"full-50.sam");
            ProjectFile.Save(fullProjectPath, new ProjectState(fullProject,"many.bmp","50","1","50","Floats",false,1,Enumerable.Repeat<string?>("pattern",50).ToArray(), null, null, setup), Array.Empty<string>());
            Check(ProjectFile.Load(fullProjectPath).Session.PixelOverrides![0] == 2 && ProjectFile.Load(fullProjectPath).Machine?.LeftPattern is not null, "50 weaves, overrides and two selvedges fit SAM entry limit");
            var less = DesignProcessor.Prepare(manyImage, 10, 10, 3);
            Check(less.Colors.Length <= 3 && less.Counts.Sum() == 100, "requested color reduction");
            Expect<ArgumentOutOfRangeException>(() => DesignProcessor.Prepare(manyImage, 10, 10, 257));
            Expect<ArgumentOutOfRangeException>(() => DesignProcessor.Prepare(manyImage, 4001, 1000, 5));
            var transparent = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] {0, 0, 0, 0}, 4);
            Check(DesignProcessor.Prepare(transparent, 1, 1, 1).Colors.Single() == 0xFFFFFF, "transparent pixels become white without blending");
            var alphaBytes = new byte[] { 0,0,0,0, 0,0,255,128, 255,0,0,127, 0,255,0,255 };
            var alphaImage = BitmapSource.Create(4, 1, 96, 96, PixelFormats.Bgra32, null, alphaBytes, 16);
            var alphaPng = new PngBitmapEncoder(); alphaPng.Frames.Add(BitmapFrame.Create(alphaImage)); string alphaPath = Path.Combine(dir, "transparent.png"); using (var f = File.Create(alphaPath)) alphaPng.Save(f);
            var alphaSession = new WorkflowSession(ImageLoader.Load(alphaPath, 0).Image); alphaSession.ApplySize(4, 1); alphaSession.ApplyColors(50);
            Check(alphaSession.Palette!.Colors.SequenceEqual(new[] { 0x00FF00, 0xFF0000, 0xFFFFFF }), "transparent PNG opens and maps alpha by threshold without extra colors");
            var largeRaw = new byte[2001 * 2000 * 4]; for (int i = 3; i < largeRaw.Length; i += 4) largeRaw[i] = 255;
            var largeInput = BitmapSource.Create(2001, 2000, 96, 96, PixelFormats.Bgra32, null, largeRaw, 2001 * 4); largeInput.Freeze();
            Check(DesignProcessor.Resize(largeInput, 1000, 1000).PixelWidth == 1000, "source over four million pixels can be resized to limit");
            var frequencies = new[] {0xCC0000,0xCC0000,0xCC0000,0xCC0000,0xCC0000,0x00CC00,0x00CC00,0x00CC00,0x0000CC};
            byte[] freqBytes = frequencies.SelectMany(c => new byte[] { (byte)c, (byte)(c >> 8), (byte)(c >> 16), 255 }).ToArray();
            var freqImage = BitmapSource.Create(frequencies.Length, 1, 96, 96, PixelFormats.Bgra32, null, freqBytes, frequencies.Length * 4);
            var frequentPalette = DesignProcessor.Prepare(freqImage, frequencies.Length, 1, 2);
            Check(frequentPalette.Colors.SequenceEqual(new[] { 0x00CC00, 0xCC0000 }) && frequentPalette.Counts.Sum() == frequencies.Length, "automatic reduction retains most frequent exact colors");
            byte[] highlightPixels = new byte[frequencies.Length * 4]; DesignProcessor.RenderHighlight(frequentPalette, 0).CopyPixels(highlightPixels, highlightPixels.Length, 0);
            Check(highlightPixels[5 * 4 + 1] == 0xCC && highlightPixels[0 * 4 + 2] != 0xCC && frequentPalette.Colors[1] == 0xCC0000, "highlight mutes others without modifying palette");
            Check(highlightPixels[4 * 4 + 2] == 255 && highlightPixels[4 * 4 + 1] == 0 && highlightPixels[0 * 4] >= 230 && highlightPixels[0 * 4 + 1] >= 230, "highlight uses red boundary and fades distant colors");
            var batchSession = restored.Session.Snapshot(); var originalPatterns = batchSession.Snapshot(); batchSession.AssignPatterns(Enumerable.Repeat(PatternLibrary.Presets[5].Pattern, batchSession.Patterns.Length).ToArray());
            Check(batchSession.Patterns.All(p => p is not null) && originalPatterns.Patterns[0]!.Values.SequenceEqual(new byte[]{0}), "batch random assignment can be undone using snapshot");
            var originalMap = DesignAnalysis.ReadBinary(batchSession.PatternPreview!); var originalPalette = batchSession.Palette!.Colors[0]; batchSession.Recolor(0, 0x123456);
            Check(batchSession.Palette!.Colors[0] == 0x123456 && originalPatterns.Palette!.Colors[0] == originalPalette && DesignAnalysis.ReadBinary(batchSession.PatternPreview!).SequenceEqual(originalMap), "swatch recoloring retains weave and undo snapshot");
            Expect<ArgumentException>(() => batchSession.Recolor(0, batchSession.Palette!.Colors[1]));
            Expect<ArgumentException>(() => batchSession.AssignPatterns(Array.Empty<WeavePattern>()));
            Check(PatternLibrary.Presets.Select(p => p.Category).Distinct().Count() >= 7 && PatternLibrary.Presets[0].Name == "p4-4_clb", "standard categorized bank preserves legacy preset indices");
            var gray = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] {128, 128, 128, 255}, 4);
            Expect<InvalidDataException>(() => DesignProcessor.ReadPattern(gray));
            var pure = DesignProcessor.ReadPattern(image);
            Check(pure.Width == 3 && pure.Height == 2 && pure.Values.SequenceEqual(pixels), "binary pattern");
            File.Delete(bmpPath); // decoder must not retain a file handle
            var app = new App { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; typeof(App).GetField("SuppressStartupForComponentTests",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(app,true); app.InitializeComponent();
            var moduleIconKinds=Enum.GetValues<ModuleKind>();
            foreach(var iconKind in moduleIconKinds)
            {
                var icon=ModuleIcons.Create(iconKind,30) as System.Windows.Shapes.Path;
                Check(StudioIconCatalog.HasGlyph(iconKind) && ModuleIcons.ResourceName(iconKind)==StudioIconCatalog.ModuleSlug(iconKind) && icon?.Data is Geometry geometry && geometry.Bounds.Width>0 && icon.StrokeThickness>0,"supplied Vazir module glyph renders " + iconKind);
            }
            foreach(var glyph in new[]{"Settings","YarnDefinition","MergeDesign","ImageToWeave"})Check(ModuleIcons.CreateResourceImage(glyph,24)?.Source is BitmapSource bitmap && bitmap.PixelWidth>0 && bitmap.PixelHeight>0,"legacy tool names resolve to supplied SVG glyphs: " + glyph);
            using(var toolManifest=System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/JacquardStudio;component/Assets/Studio/tools-icons.json"))!.Stream)
            using(var toolDocument=JsonDocument.Parse(toolManifest))
            foreach(var glyph in toolDocument.RootElement.EnumerateObject())
            {
                var vector=StudioIconCatalog.CreateTool(glyph.Name,24);
                var raster=ModuleIcons.CreateResourceImage(glyph.Name,24)?.Source as BitmapSource;
                Check(vector.Data is Geometry toolGeometry && toolGeometry.Bounds.Width>0 && raster is {PixelWidth:24,PixelHeight:24},"supplied Vazir toolbar glyph renders as vector and raster: " + glyph.Name);
            }
            Check(ModuleIcons.CreateResourceImage("missing-resource-for-test",24) is null && ModuleIcons.Create(ModuleKind.Load,24,(_,size)=>ModuleIcons.CreateResourceImage("missing-resource-for-test",size)) is System.Windows.Shapes.Path,"unknown artwork always falls back to the new vector catalog");
            var activationUi=new ActivationWindow(new UserPreferences());var activationFlags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            Check(activationUi.Content is System.Windows.Controls.Grid activationRoot && activationRoot.RowDefinitions.Count==3 && activationRoot.Children.Count==3 && activationRoot.Children.OfType<System.Windows.Controls.ScrollViewer>().SingleOrDefault()?.Content is System.Windows.Controls.StackPanel activationCards && activationCards.Children.Count>=6,"activation dialog mounts its scrollable form, status and footer instead of opening as a blank window");
            var licenseConsent=(System.Windows.Controls.CheckBox)typeof(ActivationWindow).GetField("licenseConsent",activationFlags)!.GetValue(activationUi)!;var telemetryConsent=(System.Windows.Controls.CheckBox)typeof(ActivationWindow).GetField("telemetryConsent",activationFlags)!.GetValue(activationUi)!;var registrationConsent=(System.Windows.Controls.CheckBox)typeof(ActivationWindow).GetField("registrationConsent",activationFlags)!.GetValue(activationUi)!;
            Check(licenseConsent.IsChecked==false && telemetryConsent.IsChecked==false && registrationConsent.IsChecked==false,"license lookup, full reporting, and online registration each start with separate consent");
            var licenseConsentMethod=typeof(ActivationWindow).GetMethod("LicenseCheckConsent",activationFlags)!;
            var reportOnlyPrefs=new UserPreferences {TelemetryEnabled=true};var reportOnlyActivation=new ActivationWindow(reportOnlyPrefs);
            Check(!(bool)licenseConsentMethod.Invoke(activationUi,null)! && !(bool)licenseConsentMethod.Invoke(reportOnlyActivation,null)! && !reportOnlyPrefs.SiteLicenseCheckEnabled,"full-report consent alone never grants minimal license-lookup permission");reportOnlyActivation.Close();
            var failedPrefs=new UserPreferences();var failingSaver=new Action<UserPreferences>(_=>throw new IOException("test-only save failure"));var failingCtor=typeof(ActivationWindow).GetConstructor(activationFlags,null,new[]{typeof(UserPreferences),typeof(Action<UserPreferences>)},null)!;var failingActivation=(ActivationWindow)failingCtor.Invoke(new object?[]{failedPrefs,failingSaver});
            var failedTelemetry=(System.Windows.Controls.CheckBox)typeof(ActivationWindow).GetField("telemetryConsent",activationFlags)!.GetValue(failingActivation)!;var persistTelemetry=typeof(ActivationWindow).GetMethod("PersistTelemetryConsent",activationFlags)!;persistTelemetry.Invoke(failingActivation,new object?[]{true});
            Check(!failedPrefs.TelemetryEnabled && failedTelemetry.IsChecked==false,"failed opt-in save restores the prior telemetry preference and checkbox");
            failedPrefs.TelemetryEnabled=true;failedTelemetry.IsChecked=true;persistTelemetry.Invoke(failingActivation,new object?[]{false});
            Check(failedPrefs.TelemetryEnabled && failedTelemetry.IsChecked==true,"failed opt-out save restores the prior telemetry preference and checkbox");
            var failedLicense=(System.Windows.Controls.CheckBox)typeof(ActivationWindow).GetField("licenseConsent",activationFlags)!.GetValue(failingActivation)!;failedLicense.IsChecked=true;
            Check(!(bool)licenseConsentMethod.Invoke(failingActivation,null)! && !failedPrefs.SiteLicenseCheckEnabled && !failedPrefs.SiteLicenseCheckPrompted && failedLicense.IsChecked==false,"failed license-consent save restores preference, prompted state, and checkbox");failingActivation.Close();
            typeof(ActivationWindow).GetField("device",activationFlags)!.SetValue(activationUi,new string('A',64));
            System.Windows.Controls.TextBox ActivationText(string name)=>(System.Windows.Controls.TextBox)typeof(ActivationWindow).GetField(name,activationFlags)!.GetValue(activationUi)!;
            var onlineButton=(System.Windows.Controls.Button)typeof(ActivationWindow).GetField("online",activationFlags)!.GetValue(activationUi)!;var siteCheckButton=(System.Windows.Controls.Button)typeof(ActivationWindow).GetField("siteCheck",activationFlags)!.GetValue(activationUi)!;var manualButton=(System.Windows.Controls.Button)typeof(ActivationWindow).GetField("manual",activationFlags)!.GetValue(activationUi)!;
            ActivationText("customerName").Text="علی";ActivationText("phone").Text="09120000000";Check(!onlineButton.IsEnabled && siteCheckButton.IsEnabled,"license lookup works without contact details, while new request needs all fields");ActivationText("city").Text="تهران";Check(onlineButton.IsEnabled && siteCheckButton.IsEnabled && !manualButton.IsEnabled,"online registration and license lookup are available independently of the pinned key");
            ((Task)typeof(ActivationWindow).GetMethod("ActivateOnlineAsync",activationFlags)!.Invoke(activationUi,null)!).GetAwaiter().GetResult();var activationMessage=(System.Windows.Controls.TextBlock)typeof(ActivationWindow).GetField("message",activationFlags)!.GetValue(activationUi)!;Check(activationMessage.Text.Contains("رضایت ثبت‌نام"),"online registration is blocked until its own consent is checked");
            ActivationText("token").Text="JSL1.test.test";Check(manualButton.IsEnabled && activationUi.Icon is not null && activationUi.FontFamily.Source.Contains("Vazirmatn"),"manual action responds to code and activation window has Persian font and logo");activationUi.Close();

            var blankDialog=new DesignBlankWindow(new DesignBlankSettings(120,80,32.5,25));var blankRoot=(System.Windows.Controls.DockPanel)blankDialog.Content;var blankForm=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)blankRoot.Children[1]).Content;var blankFields=blankForm.Children.OfType<System.Windows.Controls.TextBox>().ToArray();blankFields[0].Text="۱۲۰";blankFields[1].Text="۸۰";blankFields[2].Text="۳۲٫۵";blankFields[3].Text="۲۵";var blankButtons=(System.Windows.Controls.WrapPanel)blankRoot.Children[0];var blankApply=blankButtons.Children.OfType<System.Windows.Controls.Button>().Single(x=>Equals(x.Content,"ایجاد صفحه"));blankDialog.Loaded+=(_,_)=>blankDialog.Dispatcher.BeginInvoke(new Action(()=>blankApply.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent))));Check(blankDialog.ShowDialog()==true && blankDialog.Result is {Width:120,Height:80,WarpDensity:32.5,WeftDensity:25},"blank canvas dialog accepts Persian dimensions and densities");
            var designWindow=new DesignEditorWindow(blank);var designRoot=(System.Windows.Controls.DockPanel)designWindow.Content;var designBar=(System.Windows.Controls.WrapPanel)designRoot.Children[0];var designToolRail=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)designRoot.Children[1]).Content;var designProperties=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)designRoot.Children[2]).Content;var layerCard=(System.Windows.Controls.Border)designProperties.Children[2];var layerBody=(System.Windows.Controls.StackPanel)layerCard.Child;var layerContent=(System.Windows.Controls.StackPanel)layerBody.Children[1];var designLayerButtons=layerContent.Children.OfType<System.Windows.Controls.WrapPanel>().First();
            var designTopButtons=designBar.Children.OfType<System.Windows.Controls.Button>().Select(button=>button.Content?.ToString()).ToArray();var designWorkspace=(System.Windows.Controls.Grid)designRoot.Children[4];
            Check(designRoot.Children.Count==5 && designToolRail.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().Count()==16 && designToolRail.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().Any(x=>Equals(x.ToolTip,"رسم کمان")) && designToolRail.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().Any(x=>Equals(x.ToolTip,"متن")),"navy design workspace has a vertical tool rail with drawing, arc, and text tools");
            Check(new[]{"＋ تصویر","⇧ خروجی","↶ بازگشت","↷ بازانجام","برازش","۱۰۰٪","اعمال و بستن"}.All(label=>designTopButtons.Contains(label)) && designWorkspace.Children.OfType<DesignRuler>().Count()==2 && designProperties.Children.OfType<System.Windows.Controls.Border>().Count()>=6,"design header exposes file/history/zoom and the canvas has rulers plus a properties rail");
            var designAdd=designLayerButtons.Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"+ لایه"));var designApply=designBar.Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"اعمال و بستن"));
            designWindow.Loaded+=(_,_)=>designWindow.Dispatcher.BeginInvoke(new Action(()=>{designAdd.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));designApply.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));}));
            Check(designWindow.ShowDialog()==true && designWindow.Document!.Layers.Count==2 && designWindow.Result is not null,"layer editor window adds a layer and commits");
            var designCancelWindow=new DesignEditorWindow(blank);var designCancelRoot=(System.Windows.Controls.DockPanel)designCancelWindow.Content;var designCancelBar=(System.Windows.Controls.WrapPanel)designCancelRoot.Children[0];var designCancel=designCancelBar.Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"انصراف"));designCancelWindow.Loaded+=(_,_)=>designCancelWindow.Dispatcher.BeginInvoke(new Action(()=>designCancel.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent))));Check(designCancelWindow.ShowDialog()==false && designCancelWindow.Document is null,"design editor cancel discards draft");
            Check(GraphGuideWindow.Search("راپورت").Any(t=>t.Title.Contains("فلوت")) && GraphGuideWindow.Search("no-such-topic-01923").Count==0, "offline graph guide searches titles and body");
            Check(GuideDiagrams.Create("راهنمای تصویری شبیه‌سازی") is System.Windows.Controls.StackPanel, "graph guide supplies original illustration");
            var simulationEditor=new SimulationEditorWindow(b.Image,Array.Empty<string>(),new SimulationSettings(Mode:0));var simRoot=(System.Windows.Controls.DockPanel)simulationEditor.Content;var simColumns=(System.Windows.Controls.Grid)simRoot.Children[1];Check(simColumns.ColumnDefinitions.Count==2,"simulation editor has preview and settings columns");
            var simFooter=(System.Windows.Controls.StackPanel)simRoot.Children[0];var simApply=simFooter.Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"اعمال و بستن"));var simTicks=0;var simTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(20)};
            simTimer.Tick+=(_,_)=>{if(++simTicks>500){simTimer.Stop();simulationEditor.Close();}else if(simApply.IsEnabled && simTicks>1){simTimer.Stop();simApply.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));}};simTimer.Start();
            Check(simulationEditor.ShowDialog()==true && simulationEditor.Result is {RepeatX:1,RepeatY:1,Mode:0},"simulation editor renders and commits draft through apply");
            var cancelEditor=new SimulationEditorWindow(b.Image,Array.Empty<string>(),new SimulationSettings(Mode:0));var cancelRoot=(System.Windows.Controls.DockPanel)cancelEditor.Content;var cancelColumns=(System.Windows.Controls.Grid)cancelRoot.Children[1];var simSettingsPanel=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)cancelColumns.Children[1]).Content;var cancelFooter=(System.Windows.Controls.StackPanel)cancelRoot.Children[0];var simCancel=cancelFooter.Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"انصراف"));var simSave=cancelFooter.Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"ذخیره تصویر"));var cancelTicks=0;bool staleDisabled=false;var cancelTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(20)};
            cancelTimer.Tick+=(_,_)=>{if(++cancelTicks>500){cancelTimer.Stop();cancelEditor.Close();}else if(simSave.IsEnabled){simSettingsPanel.Children.OfType<System.Windows.Controls.TextBox>().First().Text="2";staleDisabled=!simSave.IsEnabled;cancelTimer.Stop();simCancel.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));}};cancelTimer.Start();Check(cancelEditor.ShowDialog()==false && cancelEditor.Result is null && staleDisabled,"simulation edits invalidate preview and cancel discards draft");
            var multiEditor=new SimulationEditorWindow(b.Image,new[]{"1","2"},new SimulationSettings(Mode:0,Wefts:new[]{new SimulatedYarn("1",0,"#FF0000","20",0),new SimulatedYarn("2",1,"#00FF00","25",1),new SimulatedYarn("extra",2,"#0000FF","31",0)}));
            var multiRoot=(System.Windows.Controls.DockPanel)multiEditor.Content;var multiGrid=(System.Windows.Controls.Grid)multiRoot.Children[1];var multiPanel=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)multiGrid.Children[1]).Content;
            var editorPresetButton=multiPanel.Children.OfType<System.Windows.Controls.Button>().Single(button=>button.Name=="ReferencePresetButton");editorPresetButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var readSimulationDraft=typeof(SimulationEditorWindow).GetMethod("ReadDraft",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;var presetDraft=(SimulationSettings)readSimulationDraft.Invoke(multiEditor,null)!;
            Check(presetDraft.WarpColor==FabricSimulation.ReferenceWarpColor && presetDraft.Weave==1 && presetDraft.Mode==1 && presetDraft.Wefts!.Single(x=>x.Id=="2").Color==FabricSimulation.ReferenceWeftColor,"graph simulation editor applies the red/ivory plain-weave preset transactionally");
            multiPanel.Children.OfType<System.Windows.Controls.TextBox>().Last().Text="42";var simulationDraft=(SimulationSettings)readSimulationDraft.Invoke(multiEditor,null)!;Check(simulationDraft.Wefts!.Single(x=>x.Id=="2").Count=="42" && simulationDraft.Wefts.Single(x=>x.Id=="extra").Color=="#0000FF","per-weft editor updates active row and preserves inactive yarn settings");multiEditor.Close();
            var graphGuide=new GraphGuideWindow();Check(graphGuide.Title.Contains("راهنما"),"offline graph guide creates successfully");graphGuide.Close();
            var reportPages=GraphReport.Render(reportValues); Check(reportPages.Count>=2 && reportPages.All(p=>p.IsFrozen), "portfolio combines connected results and paginated palette");
            string graphReportPath=Path.Combine(dir,"graph-report.pdf"); DesignReport.SavePdf(reportPages,graphReportPath,Array.Empty<string>()); Check(File.ReadAllText(graphReportPath,System.Text.Encoding.Latin1).Contains("/Count " + reportPages.Count), "graph report exports multipage PDF");
            var settingsSource=new UserPreferences {TelemetryEnabled=true};var settingsWindow=new SettingsWindow(settingsSource,new[]{(ModuleKind.Load,"طرح نقشه‌بیتی"),(ModuleKind.Resize,"تغییر اندازه"),(ModuleKind.Colors,"مدیریت رنگ")});
            var settingsTabs=(System.Windows.Controls.TabControl)((System.Windows.Controls.DockPanel)settingsWindow.Content).Children.OfType<System.Windows.Controls.TabControl>().Single();
            var settingsModulePage=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)((System.Windows.Controls.TabItem)settingsTabs.Items[1]).Content).Content;
            Check(settingsTabs.Items.Count==3 && settingsTabs.Items.OfType<System.Windows.Controls.TabItem>().Select(tab=>tab.Header?.ToString()).SequenceEqual(new[]{"ظاهر","ماژول‌ها","امنیت و مجوز"}) && settingsModulePage.Children.OfType<System.Windows.Controls.Border>().Any(),"settings dialog groups appearance, module visibility, and security in scrollable tabs");
            var settingsAppearancePage=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)((System.Windows.Controls.TabItem)settingsTabs.Items[0]).Content).Content;
            var settingsThemeSelector=settingsAppearancePage.Children.OfType<System.Windows.Controls.Border>().SelectMany(card=>((System.Windows.Controls.StackPanel)card.Child).Children.OfType<System.Windows.Controls.ComboBox>()).Single();
            Check(settingsThemeSelector.Name=="ThemeSelection" && settingsThemeSelector.ItemsSource is string[] themeNames && themeNames.SequenceEqual(new[]{"ژاکارد — آبی کبالت","تیره — مسی","روشن — سبز","آرام — سبز مریم‌گلی","اقیانوس"}) && settingsThemeSelector.SelectedIndex==0 && settingsThemeSelector.IsEnabled,"settings default to Jacquard Vazir and make the retained palettes selectable");
            var settingsSecurityPage=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)((System.Windows.Controls.TabItem)settingsTabs.Items[2]).Content).Content;var reportCard=(System.Windows.Controls.Border)settingsSecurityPage.Children.OfType<System.Windows.Controls.Border>().Last();var reportContent=(System.Windows.Controls.StackPanel)((System.Windows.Controls.StackPanel)reportCard.Child).Children.OfType<System.Windows.Controls.StackPanel>().Single();
            Check(reportContent.Children.OfType<System.Windows.Controls.CheckBox>().Single().IsChecked==true && settingsWindow.Result.TelemetryEnabled && !ReferenceEquals(settingsWindow.Result.HiddenModules,settingsSource.HiddenModules),"settings exposes the persisted full-report consent as an independent preference");settingsWindow.Close();
            var moduleWindow = new ModuleWindow(); Check(((System.Windows.Controls.Button)moduleWindow.FindName("SettingsRailButton")).Content is System.Windows.Shapes.Path,"settings rail button uses the supplied Vazir SVG glyph"); Check(moduleWindow.FindName("SnackbarPresenter") is Wpf.Ui.Controls.SnackbarPresenter,"module workspace registers a WPF-UI snackbar presenter"); var moduleFlags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;var graphField=typeof(ModuleWindow).GetField("graph",moduleFlags)!;
            var inspectorPanel=(System.Windows.Controls.ContentControl)moduleWindow.FindName("InspectorHost");var inspectorScroll=(System.Windows.Controls.ScrollViewer)moduleWindow.FindName("InspectorScrollHost");
            var inspectorFrame=(System.Windows.Controls.Border)moduleWindow.FindName("InspectorPanel");
            Check(inspectorPanel.Visibility==System.Windows.Visibility.Visible && ReferenceEquals(inspectorPanel.Content,inspectorScroll) && inspectorScroll.Content is System.Windows.Controls.StackPanel && inspectorFrame.Visibility==System.Windows.Visibility.Visible,"selected-module settings are docked in the live right inspector panel");
            var workspaceLayout=(System.Windows.Controls.Grid)moduleWindow.FindName("WorkspaceMain");
            var workspaceColumns=(System.Windows.Controls.Grid)moduleWindow.FindName("WorkspaceColumns");
            var navigationRail=(System.Windows.Controls.Border)moduleWindow.FindName("NavigationRail");
            var libraryFrame=(System.Windows.Controls.Border)moduleWindow.FindName("LibraryPanel");
            Check(navigationRail.Visibility==System.Windows.Visibility.Visible && workspaceLayout.RowDefinitions.Count==2 && workspaceColumns.ColumnDefinitions[0].Width.Value==62 && workspaceColumns.ColumnDefinitions[1].Width.Value==300 && workspaceColumns.ColumnDefinitions[3].Width.Value==350 && System.Windows.Controls.Grid.GetColumn(libraryFrame)==1 && System.Windows.Controls.Grid.GetColumn(inspectorFrame)==3,"Vazir workspace docks the module catalog left, dotted canvas center, and inspector right");
            Check(((System.Windows.Controls.ScrollViewer)moduleWindow.FindName("NavigationScrollViewer")).VerticalScrollBarVisibility==System.Windows.Controls.ScrollBarVisibility.Hidden && moduleWindow.FindName("NavigationScrollUpButton") is System.Windows.Controls.Button && moduleWindow.FindName("NavigationScrollDownButton") is System.Windows.Controls.Button && moduleWindow.FindName("ModuleSearchBox") is System.Windows.Controls.TextBox,"compact SVG command rail and searchable module library retain accessible scrolling controls");
            var toolNames=new[]{"NewRailButton","OpenRailButton","SaveRailButton","SaveAsRailButton","FitAllRailButton","AddTextRailButton","AddFrameRailButton","ArrangeRailButton","PresetRailButton","CustomPresetsRailButton","ClearAllRailButton","ZoomInRailButton","ZoomOutRailButton","DeleteRailButton","CheckUpdatesButton","RunRailButton","LibraryRailButton","InspectorRailButton","SettingsRailButton","HelpRailButton","AboutRailButton"};
            Check(moduleWindow.FindName("NodeToolbar") is null && toolNames.All(name=>moduleWindow.FindName(name) is System.Windows.Controls.Button button && button.Content is System.Windows.Shapes.Path) && moduleWindow.FindName("ThemeToggle") is null && moduleWindow.FindName("LegacyWorkspaceButton") is null && moduleWindow.FindName("AlertAnimations") is System.Windows.Controls.Primitives.ToggleButton alertButton && alertButton.Content is System.Windows.Shapes.Path,"toolbar actions use the supplied vector glyphs and the obsolete theme switch is absent");
            Check(moduleWindow.GetType().BaseType==typeof(Wpf.Ui.Controls.FluentWindow) && moduleWindow.WindowStyle==System.Windows.WindowStyle.None && moduleWindow.FindName("TitleBar") is System.Windows.Controls.Border && new[]{"MinimizeWindowButton","MaximizeWindowButton","CloseWindowButton"}.All(name=>moduleWindow.FindName(name) is System.Windows.Controls.Button),"module workspace uses the custom Fluent title bar");
            var presetRailButton=(System.Windows.Controls.Button)moduleWindow.FindName("CustomPresetsRailButton");Check(System.Windows.Automation.AutomationProperties.GetName(presetRailButton)=="زنجیره‌های سفارشی" && presetRailButton.ToolTip is string presetTooltip && presetTooltip.Contains("ذخیره"),"local custom-chain management is discoverable and named for assistive technology");
            var moduleInspector=(System.Windows.Controls.StackPanel)moduleWindow.FindName("Inspector");
            var moduleSummary=moduleInspector.Children.OfType<System.Windows.Controls.Border>().Single(border=>Equals(border.Tag,"module-summary"));
            var moduleOptions=moduleInspector.Children.OfType<System.Windows.Controls.StackPanel>().Single(panel=>Equals(panel.Tag,"module-options"));
            var sourceCard=moduleOptions.Children.OfType<System.Windows.Controls.Border>().Single(border=>Equals(border.Tag,"module-source-card"));
            var sourceActions=(System.Windows.Controls.StackPanel)((System.Windows.Controls.StackPanel)sourceCard.Child).Children.OfType<System.Windows.Controls.StackPanel>().Single();
            var chooseSourceButton=sourceActions.Children.OfType<System.Windows.Controls.Button>().Single();
            Check(moduleSummary.Child is System.Windows.Controls.Grid && moduleInspector.Children.OfType<System.Windows.Controls.TabControl>().Count()==0 && Equals(chooseSourceButton.Content,"انتخاب فایل و صفحه"),"inspector opens on a clear source action instead of an empty overview tab");
            var statusMetadata=(System.Windows.Controls.TextBlock)moduleWindow.FindName("StatusMetadata");
            Check(statusMetadata.Text.Contains(AppVersion.Display) && statusMetadata.Text.Contains("10") && statusMetadata.Text.Contains("میرخلیلی"),"status bar shows application version, module count, and software owner");
            Check(moduleWindow.FindName("InspectorRailButton") is System.Windows.Controls.Button && moduleWindow.FindName("LibraryRailButton") is System.Windows.Controls.Button && inspectorPanel.Visibility==System.Windows.Visibility.Visible,"both side panels have accessible rail controls and begin visible");
            var libraryPanel=(System.Windows.Controls.Border)moduleWindow.FindName("LibraryPanel");var libraryColumn=workspaceColumns.ColumnDefinitions[1];var inspectorColumn=workspaceColumns.ColumnDefinitions[3];
            var libraryToggle=(System.Windows.Controls.Button)moduleWindow.FindName("LibraryRailButton");var inspectorToggle=(System.Windows.Controls.Button)moduleWindow.FindName("InspectorRailButton");
            libraryToggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(libraryPanel.Visibility==System.Windows.Visibility.Collapsed && libraryColumn.Width.Value==0,"library panel can be hidden while the workspace remains available");
            libraryToggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(libraryPanel.Visibility==System.Windows.Visibility.Visible && libraryColumn.Width.Value==300,"hidden module library can be reopened at its normal width");
            inspectorToggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(inspectorFrame.Visibility==System.Windows.Visibility.Collapsed && inspectorColumn.Width.Value==0,"inspector panel can be hidden independently of the module library");
            inspectorToggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(inspectorFrame.Visibility==System.Windows.Visibility.Visible && inspectorColumn.Width.Value==350,"hidden inspector can be reopened at its normal width");
            var moduleGraph = (ModuleGraph)typeof(ModuleWindow).GetField("graph",moduleFlags)!.GetValue(moduleWindow)!;
            var sourceNode=moduleGraph.Nodes[0];var savedSourcePng=sourceNode.ImagePng;var savedSourceLabel=sourceNode.Label;int savedSourcePage=sourceNode.SourcePage;
            sourceNode.ImagePng=ModuleExecutor.EmbedImage(inputImage);sourceNode.Label="preview-test.png";sourceNode.SourcePage=0;typeof(ModuleWindow).GetMethod("Inspect",moduleFlags)!.Invoke(moduleWindow,null);
            moduleOptions=moduleInspector.Children.OfType<System.Windows.Controls.StackPanel>().Single(panel=>Equals(panel.Tag,"module-options"));
            var loadedSourceCard=moduleOptions.Children.OfType<System.Windows.Controls.Border>().Single(border=>Equals(border.Tag,"module-source-card"));var loadedSourceBody=(System.Windows.Controls.StackPanel)loadedSourceCard.Child;
            var sourcePreviewFrame=loadedSourceBody.Children.OfType<System.Windows.Controls.Border>().SingleOrDefault(border=>border.Child is System.Windows.Controls.Image);
            Check(Equals(((System.Windows.Controls.StackPanel)loadedSourceBody.Children.OfType<System.Windows.Controls.StackPanel>().Single()).Children.OfType<System.Windows.Controls.Button>().Single().Content,"تغییر فایل و صفحه") && sourcePreviewFrame?.Child is System.Windows.Controls.Image sourcePreview && sourcePreview.Source is System.Windows.Media.Imaging.BitmapSource previewBitmap && previewBitmap.PixelWidth==inputImage.PixelWidth && previewBitmap.PixelHeight==inputImage.PixelHeight,"loaded source module shows a correctly sized preview and a clear replace action");
            sourceNode.ImagePng=savedSourcePng;sourceNode.Label=savedSourceLabel;sourceNode.SourcePage=savedSourcePage;typeof(ModuleWindow).GetMethod("Inspect",moduleFlags)!.Invoke(moduleWindow,null);
            var selectedModuleField=typeof(ModuleWindow).GetField("selected",moduleFlags)!;var selectedModuleBefore=selectedModuleField.GetValue(moduleWindow);
            var temporaryMachine=moduleGraph.Add(ModuleKind.MachineDefinition,1200,650);selectedModuleField.SetValue(moduleWindow,temporaryMachine.Id);typeof(ModuleWindow).GetMethod("Inspect",moduleFlags)!.Invoke(moduleWindow,null);
            var groupedModuleTabs=moduleInspector.Children.OfType<System.Windows.Controls.TabControl>().Single();
            Check(groupedModuleTabs.Items.OfType<System.Windows.Controls.TabItem>().Select(tab=>tab.Header?.ToString()).SequenceEqual(new[]{"ابعاد ماشین","سازنده و فایل ماشین"}) && groupedModuleTabs.SelectedItem is System.Windows.Controls.TabItem activeMachinePage && Equals(activeMachinePage.Header,"سازنده و فایل ماشین"),"multi-section module options are grouped into clear tabs and open on the active settings section");
            moduleGraph.Remove(temporaryMachine.Id);selectedModuleField.SetValue(moduleWindow,selectedModuleBefore);typeof(ModuleWindow).GetMethod("Inspect",moduleFlags)!.Invoke(moduleWindow,null);
            static double Brightness(Brush brush) { var c=((SolidColorBrush)brush).Color; return .2126*c.R+.7152*c.G+.0722*c.B; }
            ThemeManager.Apply("dark",false);
            var darkAccent=Color.FromRgb(0xC9,0xA5,0x8B);
            Check(ThemeManager.Current=="dark" && ThemeManager.AvailableThemes.Count==5 && !ThemeManager.IsLight && ((SolidColorBrush)app.FindResource("Accent")).Color==darkAccent && ((SolidColorBrush)app.FindResource("ActionBackground")).Color==darkAccent && ((SolidColorBrush)app.FindResource("GraphGrid")).Color==Color.FromRgb(0x31,0x30,0x2F) && Brightness((Brush)app.FindResource("PrimaryText"))>Brightness((Brush)app.FindResource("GraphNode"))+100,"selectable retained dark theme applies its warm accent and readable dark surfaces");
            Check(((SolidColorBrush)app.FindResource("GraphBackground")).Color==Color.FromRgb(0x22,0x22,0x22) && ((SolidColorBrush)app.FindResource("GraphSourceImage")).Color==Color.FromRgb(0x3B,0x3B,0x49),"dark graph and source nodes use distinct low-glare surfaces");
            ThemeManager.Apply(ThemeManager.ThemeId,false);
            var jacquardIcon=ModuleIcons.Create(ModuleKind.Load,32) as System.Windows.Shapes.Path;
            Check(jacquardIcon?.Data is Geometry iconGeometry && iconGeometry.Bounds.Width>0 && ModuleIcons.BackgroundColor(ModuleKind.Load) is null && ModuleIcons.CreateResourceVisual("Settings",22) is System.Windows.Shapes.Path && ((System.Windows.Controls.Button)moduleWindow.FindName("SettingsRailButton")).Content is System.Windows.Shapes.Path,"module and toolbar artwork render from the supplied SVG geometry catalog");
            var themedInput=new System.Windows.Controls.TextBox(); ((System.Windows.Controls.StackPanel)moduleWindow.FindName("Inspector")).Children.Add(themedInput); themedInput.ApplyTemplate(); Check(Brightness(themedInput.Foreground)+100 < Brightness(themedInput.Background), "Vazir text input has readable foreground/background contrast");
            var themedCombo=new System.Windows.Controls.ComboBox { ItemsSource=new[]{"one", "two"}, SelectedIndex=0 }; ((System.Windows.Controls.StackPanel)moduleWindow.FindName("Inspector")).Children.Add(themedCombo); themedCombo.ApplyTemplate(); Check(themedCombo.Template.FindName("Popup",themedCombo) is System.Windows.Controls.Primitives.Popup, "styled combo retains dropdown popup");
            var moduleLibrary = (System.Windows.Controls.StackPanel)moduleWindow.FindName("ModuleLibrary");
            var moduleLibraryScroll=(System.Windows.Controls.ScrollViewer)moduleWindow.FindName("ModuleLibraryScroll");
            var libraryGroups=moduleLibrary.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().ToArray();
            var libraryCards=libraryGroups.SelectMany(group=>group.Children.OfType<System.Windows.Controls.Border>()).Where(card=>Equals(card.Tag,"module-tile")).ToArray();
            var groupHeaders=moduleLibrary.Children.OfType<System.Windows.Controls.Button>().ToArray();
            Check(libraryGroups.Length==5 && libraryGroups.All(group=>group.Columns==2) && groupHeaders.Length==5 && libraryCards.Length==33 && libraryCards.All(card=>Math.Abs(card.Width-card.Height)<.1) && libraryCards.Select(card=>card.Width).Distinct().Count()==1 && libraryCards.All(card=>!((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.Button>().Any(button=>button.Tag is ModuleKind kind && kind==ModuleKind.AiEdit)) && libraryCards.Count(card=>((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.Button>().Any(button=>button.Tag is ModuleKind kind && kind==ModuleKind.AiAdvisor))==1 && moduleGraph.Nodes.Count==10 && moduleGraph.Edges.Count==9 && moduleLibraryScroll.VerticalScrollBarVisibility==System.Windows.Controls.ScrollBarVisibility.Hidden && workspaceColumns.ColumnDefinitions[1].Width.Value==300 && workspaceColumns.ColumnDefinitions[3].Width.Value==350,"FCC-only two-column module catalog has 33 equal tiles, hides legacy image editing, and retains five collapsible categories and the starter graph");
            var searchBox=(System.Windows.Controls.TextBox)moduleWindow.FindName("ModuleSearchBox");searchBox.Text="مشاور";
            Check(moduleLibrary.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().SelectMany(group=>group.Children.OfType<System.Windows.Controls.Border>()).Count()==1,"module search filters the categorized library by Persian name");searchBox.Clear();
            groupHeaders[0].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(moduleLibrary.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Count()==4,"module category headers collapse their tile groups");
            moduleLibrary.Children.OfType<System.Windows.Controls.Button>().First().RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(moduleLibrary.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Count()==5,"collapsed module group can be reopened");
            var aiFavoriteTileBefore=libraryCards.Single(card=>((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.Button>().Any(button=>button.Tag is ModuleKind kind && kind==ModuleKind.AiAdvisor));
            var favoriteButton=((System.Windows.Controls.Grid)aiFavoriteTileBefore.Child).Children.OfType<System.Windows.Controls.Button>().Single(button=>System.Windows.Automation.AutomationProperties.GetName(button).Contains("نشان‌شده‌ها",StringComparison.Ordinal));
            var preferencesField=typeof(ModuleWindow).GetField("preferences",moduleFlags)!;var originalFavoriteSet=((UserPreferences)preferencesField.GetValue(moduleWindow)!).FavoriteModules.ToHashSet(StringComparer.Ordinal);
            bool initiallyFavorited=originalFavoriteSet.Contains(ModuleKind.AiAdvisor.ToString());
            favoriteButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(UserPreferences.Load().FavoriteModules.Contains(ModuleKind.AiAdvisor.ToString())!=initiallyFavorited,"module favorite toggle persists the selected FCC advisor state");
            var favoriteTile=moduleLibrary.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().SelectMany(group=>group.Children.OfType<System.Windows.Controls.Border>()).Single(card=>((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.Button>().Any(button=>button.Tag is ModuleKind kind && kind==ModuleKind.AiAdvisor));
            ((System.Windows.Controls.Grid)favoriteTile.Child).Children.OfType<System.Windows.Controls.Button>().Single(button=>System.Windows.Automation.AutomationProperties.GetName(button).Contains("نشان‌شده‌ها",StringComparison.Ordinal)).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(UserPreferences.Load().FavoriteModules.ToHashSet(StringComparer.Ordinal).SetEquals(originalFavoriteSet),"favorite state can be removed and its prior preferences restored");
            var resizeTile=libraryCards.Single(card=>((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.Button>().Any(button=>button.Tag is ModuleKind kind && kind==ModuleKind.Resize));var resizeSurface=(System.Windows.Controls.Grid)resizeTile.Child;
            resizeSurface.Children.OfType<System.Windows.Controls.Button>().Single(button=>button.Tag is ModuleKind kind && kind==ModuleKind.Resize).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var addedResize = moduleGraph.Nodes.Last(); Check(moduleGraph.Nodes.Count == 11 && addedResize.Kind == ModuleKind.Resize, "adding a second independent module through a library tile");
            var firstLibraryTile=libraryCards.Single(card=>((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.Button>().Any(button=>button.Tag is ModuleKind kind && kind==ModuleKind.Load));var firstLibrarySurface=(System.Windows.Controls.Grid)firstLibraryTile.Child;
            var aiLibraryTile=libraryCards.Single(card=>((System.Windows.Controls.Grid)card.Child).Children.OfType<System.Windows.Controls.Button>().Any(button=>button.Tag is ModuleKind kind && kind==ModuleKind.AiAdvisor));var aiLibrarySurface=(System.Windows.Controls.Grid)aiLibraryTile.Child;
            var moduleHelp=firstLibrarySurface.Children.OfType<System.Windows.Controls.Button>().Single(button=>System.Windows.Automation.AutomationProperties.GetName(button)=="راهنمای طرح نقشه‌بیتی");
            var aiConfigure=aiLibrarySurface.Children.OfType<System.Windows.Controls.Button>().Single(button=>System.Windows.Automation.AutomationProperties.GetName(button)=="تنظیم اتصال FCC");
            Check(moduleHelp.Parent==firstLibrarySurface && aiConfigure.Parent==aiLibrarySurface && moduleHelp.HorizontalAlignment==System.Windows.HorizontalAlignment.Left && moduleHelp.VerticalAlignment==System.Windows.VerticalAlignment.Top && moduleHelp.Margin.Left>=5 && aiConfigure.HorizontalAlignment==System.Windows.HorizontalAlignment.Right && aiConfigure.VerticalAlignment==System.Windows.VerticalAlignment.Bottom && favoriteButton.VerticalAlignment==System.Windows.VerticalAlignment.Top,"module help, settings, and favorite controls occupy separate accessible corners");
            var nodeLayer = (System.Windows.Controls.Canvas)moduleWindow.FindName("NodeLayer");
            var startupVisual=new StartupSplashWindow();var splashGrid=(System.Windows.Controls.Grid)startupVisual.Content;var splashCard=splashGrid.Children.OfType<System.Windows.Controls.Border>().Single();var splashContent=(System.Windows.Controls.StackPanel)splashCard.Child;var splashLogo=splashContent.Children.OfType<System.Windows.Controls.Image>().Single();Check(splashContent.Children.OfType<System.Windows.Controls.TextBlock>().Any(text=>text.Text=="JACQUARD") && splashContent.Children.OfType<System.Windows.Controls.TextBlock>().Any(text=>text.Text=="STUDIO  /  VAZIR DESIGN") && splashLogo.Source is BitmapSource && startupVisual.Background is SolidColorBrush splashBrush && splashBrush.Color==Color.FromRgb(0xF4,0xF6,0xFA),"startup uses the new cobalt Jacquard mark and light Vazir appearance, not the legacy SAM theme");startupVisual.Close();
            var nodeVisual=(System.Windows.Controls.Border)nodeLayer.Children[0];var visualNode=moduleGraph.Nodes[0];
            var nodeShapes=(Dictionary<Guid,System.Windows.Shapes.Shape>)typeof(ModuleWindow).GetField("nodeShapes",moduleFlags)!.GetValue(moduleWindow)!;
            var sourceShape=nodeShapes[visualNode.Id];
            var sourceVisualGrid=(System.Windows.Controls.Grid)nodeVisual.Child;var sourceContent=(System.Windows.Controls.Grid)sourceVisualGrid.Children[0];var sourceGlyphWell=sourceContent.Children.OfType<System.Windows.Controls.Grid>().Single();var sourceIcon=sourceGlyphWell.Children.OfType<System.Windows.Shapes.Path>().Single();
            Check(nodeVisual.Width==258 && nodeVisual.Height==124 && sourceShape is System.Windows.Shapes.Ellipse && Math.Abs(sourceShape.Width-60.8)<.01 && Math.Abs(sourceShape.Height-60.8)<.01 && Math.Abs(sourceIcon.Width-31.2)<.01 && Math.Abs(sourceIcon.Height-31.2)<.01,"node geometry and SVG icon are exactly 20 percent smaller while the card layout stays compact");
            var wireLayer=(System.Windows.Controls.Canvas)moduleWindow.FindName("WireLayer");var graphCanvasForWires=(System.Windows.Controls.Canvas)moduleWindow.FindName("GraphCanvas");
            System.Windows.Shapes.Path[] VisibleWires()=>wireLayer.Children.OfType<System.Windows.Shapes.Path>().Where(path=>path.StrokeThickness==2.5 && path.Data is PathGeometry pathGeometry && pathGeometry.Figures.Count==1 && pathGeometry.Figures[0].Segments.Count>0).ToArray();
            System.Windows.Controls.Button[] WireInsertButtons()=>wireLayer.Children.OfType<System.Windows.Controls.Button>().Where(button=>Equals(button.ToolTip,"درج ماژول سازگار در این اتصال")).ToArray();
            List<Point> FlattenWire(System.Windows.Shapes.Path path)
            {
                var flattened=((PathGeometry)path.Data).GetFlattenedPathGeometry(.5,ToleranceType.Absolute);var figure=flattened.Figures.Single();var points=new List<Point>{figure.StartPoint};
                foreach(var segment in figure.Segments){if(segment is LineSegment line)points.Add(line.Point);else if(segment is PolyLineSegment polyline)points.AddRange(polyline.Points);}
                return points;
            }
            System.Windows.Controls.Canvas PortLayerFor(ModuleNode node)
            {
                var card=nodeLayer.Children.OfType<System.Windows.Controls.Border>().Single(item=>Math.Abs(System.Windows.Controls.Canvas.GetLeft(item)-node.X)<.1 && Math.Abs(System.Windows.Controls.Canvas.GetTop(item)-node.Y)<.1);
                return (System.Windows.Controls.Canvas)((System.Windows.Controls.Grid)card.Child).Children[1];
            }
            bool SocketTouchesBoundary(ModuleNode node,Point endpoint,Color? expectedColor)
            {
                foreach(var socket in PortLayerFor(node).Children.OfType<System.Windows.Shapes.Ellipse>())
                {
                    double left=System.Windows.Controls.Canvas.GetLeft(socket),top=System.Windows.Controls.Canvas.GetTop(socket);
                    bool centered=Math.Abs(endpoint.X-(node.X+left+socket.Width/2))<.1 && Math.Abs(endpoint.Y-(node.Y+top+socket.Height/2))<.1;
                    if(centered && (expectedColor is null || socket.Fill is SolidColorBrush brush && brush.Color==expectedColor.Value))return true;
                }
                return false;
            }
            var nodeShapeBoundsMethod=typeof(ModuleWindow).GetMethod("NodeShapeBounds",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!;
            Rect ShapeBoundsFor(ModuleNode node)=>(Rect)nodeShapeBoundsMethod.Invoke(null,new object?[]{node})!;
            static double DistanceToSegment(Point point,Point start,Point end)
            {
                var segment=end-start;double lengthSquared=segment.LengthSquared;
                double t=lengthSquared<1e-9?0:Math.Clamp(((point-start).X*segment.X+(point-start).Y*segment.Y)/lengthSquared,0,1);
                return (point-(start+segment*t)).Length;
            }
            bool PointOnNodeShape(ModuleNode node,Point point)
            {
                var bounds=ShapeBoundsFor(node);var local=new Point(point.X-bounds.Left,point.Y-bounds.Top);var shape=nodeShapes[node.Id];
                if(shape is System.Windows.Shapes.Ellipse)
                {
                    double rx=shape.Width/2,ry=shape.Height/2;
                    return Math.Abs(((local.X-rx)*(local.X-rx))/(rx*rx)+((local.Y-ry)*(local.Y-ry))/(ry*ry)-1)<.02;
                }
                if(shape is System.Windows.Shapes.Polygon polygon)
                {
                    for(int i=0;i<polygon.Points.Count;i++)if(DistanceToSegment(local,polygon.Points[i],polygon.Points[(i+1)%polygon.Points.Count])<.25)return true;
                    return false;
                }
                double centerX=bounds.Width/2,centerY=bounds.Height/2;
                return Math.Abs(local.X)<.25 && Math.Abs(local.Y-centerY)<.25
                    || Math.Abs(local.X-bounds.Width)<.25 && Math.Abs(local.Y-centerY)<.25
                    || Math.Abs(local.Y)<.25 && Math.Abs(local.X-centerX)<.25
                    || Math.Abs(local.Y-bounds.Height)<.25 && Math.Abs(local.X-centerX)<.25;
            }
            bool ConnectionsUseVisibleSockets(ModuleGraph candidateGraph)
            {
                var wires=VisibleWires();if(wires.Length!=candidateGraph.Edges.Count)return false;
                foreach(var pair in wires.Zip(candidateGraph.Edges))
                {
                    var points=FlattenWire(pair.First);var source=candidateGraph.Nodes.Single(node=>node.Id==pair.Second.From);var target=candidateGraph.Nodes.Single(node=>node.Id==pair.Second.To);
                    if(points.Count<2 || pair.First.Stroke is not SolidColorBrush wireColor || !SocketTouchesBoundary(source,points[0],wireColor.Color) || !SocketTouchesBoundary(target,points[^1],null))return false;
                }
                return true;
            }
            static bool InsideNode(ModuleNode node,Point point)=>point.X>node.X+.5 && point.X<node.X+258-.5 && point.Y>node.Y+.5 && point.Y<node.Y+124-.5;
            static bool InsideDescription(ModuleNode node,Point point)=>point.X>node.X+96+.5 && point.X<node.X+258-.5 && point.Y>node.Y+.5 && point.Y<node.Y+124-.5;
            static double DistanceToRoute(Point point,IReadOnlyList<Point> points)
            {
                double result=double.PositiveInfinity;for(int i=1;i<points.Count;i++){var segment=points[i]-points[i-1];double length=segment.LengthSquared;double t=length<1e-9?0:Math.Clamp(((point-points[i-1]).X*segment.X+(point-points[i-1]).Y*segment.Y)/length,0,1);result=Math.Min(result,(point-(points[i-1]+segment*t)).Length);}return result;
            }
            bool WiresAvoidCards(ModuleGraph candidateGraph)
            {
                var wires=VisibleWires();if(wires.Length!=candidateGraph.Edges.Count)return false;
                foreach(var pair in wires.Zip(candidateGraph.Edges))
                {
                    var wire=pair.First;var edge=pair.Second;var points=FlattenWire(wire);var source=candidateGraph.Nodes.Single(node=>node.Id==edge.From);var target=candidateGraph.Nodes.Single(node=>node.Id==edge.To);
                    if(points.Count<2 || !PointOnNodeShape(source,points[0]) || !PointOnNodeShape(target,points[^1])){Console.WriteLine($"Wire endpoint check: {source.Kind}({source.X},{source.Y}) -> {target.Kind}({target.X},{target.Y}), points={points.Count}, start={points.FirstOrDefault()}, end={points.LastOrDefault()}");return false;}
                    for(int segment=1;segment<points.Count;segment++)
                    {
                        var start=points[segment-1];var end=points[segment];int steps=Math.Max(1,(int)Math.Ceiling((end-start).Length/4));
                        for(int step=0;step<=steps;step++)
                        {
                            var sample=start+(end-start)*((double)step/steps);
                            foreach(var node in candidateGraph.Nodes)
                            {
                                if((node.Id==source.Id || node.Id==target.Id) ? InsideDescription(node,sample) : InsideNode(node,sample)){Console.WriteLine($"Wire overlaps card: {source.Kind}({source.X},{source.Y}) -> {target.Kind}({target.X},{target.Y}) at ({sample.X:0.0},{sample.Y:0.0}), blocked={node.Kind}({node.X},{node.Y}), segment={start}->{end}");return false;}
                            }
                        }
                    }
                    int childIndex=wireLayer.Children.IndexOf(wire);if(childIndex<0 || wireLayer.Children[childIndex+1] is not System.Windows.Shapes.Path arrow || arrow.Data is not PathGeometry arrowGeometry)return false;
                    var arrowFigure=arrowGeometry.Figures.Single();var arrowLines=arrowFigure.Segments.OfType<LineSegment>().ToArray();if(arrowLines.Length!=2)return false;
                    var baseCenter=new Point((arrowLines[0].Point.X+arrowLines[1].Point.X)/2,(arrowLines[0].Point.Y+arrowLines[1].Point.Y)/2);var arrowDirection=arrowFigure.StartPoint-baseCenter;var pathDirection=points[^1]-points[^2];
                    if((arrowFigure.StartPoint-points[^1]).Length>.1 || arrowDirection.X*pathDirection.X+arrowDirection.Y*pathDirection.Y<=0){Console.WriteLine($"Wire arrow check: {source.Kind}({source.X},{source.Y}) -> {target.Kind}({target.X},{target.Y}), arrow={arrowFigure.StartPoint}, end={points[^1]}, direction={arrowDirection}, path={pathDirection}");return false;}
                }
                return true;
            }
            bool InsertButtonsLeaveWireVisible(ModuleGraph candidateGraph)
            {
                var wires=VisibleWires();var buttons=WireInsertButtons();if(buttons.Length!=candidateGraph.Edges.Count || wires.Length!=buttons.Length)return false;
                foreach(var pair in wires.Zip(buttons))
                {
                    var points=FlattenWire(pair.First);double x=System.Windows.Controls.Canvas.GetLeft(pair.Second)+pair.Second.Width/2,y=System.Windows.Controls.Canvas.GetTop(pair.Second)+pair.Second.Height/2;
                    if(DistanceToRoute(new Point(x,y),points)<13)return false;
                    var buttonBounds=new Rect(System.Windows.Controls.Canvas.GetLeft(pair.Second),System.Windows.Controls.Canvas.GetTop(pair.Second),pair.Second.Width,pair.Second.Height);
                    if(candidateGraph.Nodes.Any(node=>buttonBounds.IntersectsWith(new Rect(node.X,node.Y,258,124))))return false;
                }
                return true;
            }
            Check(VisibleWires().Length==moduleGraph.Edges.Count && WiresAvoidCards(moduleGraph) && ConnectionsUseVisibleSockets(moduleGraph) && InsertButtonsLeaveWireVisible(moduleGraph),"every connector joins matching sockets on the actual node outlines, stays out of descriptions and intermediate cards, points at its destination, and leaves room for the splice control");
            Check(graphCanvasForWires.Children.IndexOf(wireLayer)<graphCanvasForWires.Children.IndexOf(nodeLayer) && nodeVisual.Background==Brushes.Transparent,"node labels remain in a transparent layer above connector lines");
            var originalNodePositions=moduleGraph.Nodes.Select(node=>(node.X,node.Y)).ToArray();moduleGraph.Arrange(3,4);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            Check(VisibleWires().Length==moduleGraph.Edges.Count && WiresAvoidCards(moduleGraph) && ConnectionsUseVisibleSockets(moduleGraph) && InsertButtonsLeaveWireVisible(moduleGraph),"arranged graph routes backward wires through clear lanes, keeps both endpoint sockets attached, and avoids hiding lines behind intermediate nodes");
            for(int i=0;i<moduleGraph.Nodes.Count;i++){moduleGraph.Nodes[i].X=originalNodePositions[i].X;moduleGraph.Nodes[i].Y=originalNodePositions[i].Y;}typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            var routingGraph=new ModuleGraph();var reverseSource=routingGraph.Add(ModuleKind.Load,4500,100);var reverseTarget=routingGraph.Add(ModuleKind.Resize,4100,100);routingGraph.Connect(reverseSource.Id,reverseTarget.Id,"image");
            var downSource=routingGraph.Add(ModuleKind.Load,5000,100);var downTarget=routingGraph.Add(ModuleKind.Resize,5000,350);routingGraph.Connect(downSource.Id,downTarget.Id,"image");
            var upSource=routingGraph.Add(ModuleKind.Load,5500,400);var upTarget=routingGraph.Add(ModuleKind.Resize,5500,100);routingGraph.Connect(upSource.Id,upTarget.Id,"image");
            typeof(ModuleWindow).GetField("graph",moduleFlags)!.SetValue(moduleWindow,routingGraph);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            var reversePortLayer=(System.Windows.Controls.Canvas)((System.Windows.Controls.Grid)((System.Windows.Controls.Border)nodeLayer.Children[1]).Child).Children[1];var downPortLayer=(System.Windows.Controls.Canvas)((System.Windows.Controls.Grid)((System.Windows.Controls.Border)nodeLayer.Children[3]).Child).Children[1];var upPortLayer=(System.Windows.Controls.Canvas)((System.Windows.Controls.Grid)((System.Windows.Controls.Border)nodeLayer.Children[5]).Child).Children[1];
            Check(WiresAvoidCards(routingGraph),"reverse, downward, and upward connector geometry avoids node cards and points arrowheads at destinations");
            Check(ConnectionsUseVisibleSockets(routingGraph),"reverse, downward, and upward connector endpoints match their colored sockets");
            Check(InsertButtonsLeaveWireVisible(routingGraph),"reverse, downward, and upward insertion buttons leave the full connectors visible");
            Check(reversePortLayer.Children.OfType<System.Windows.Shapes.Ellipse>().Any() && downPortLayer.Children.OfType<System.Windows.Shapes.Ellipse>().Any() && upPortLayer.Children.OfType<System.Windows.Shapes.Ellipse>().Any(),"reverse, downward, and upward target nodes all render input sockets");
            var blockedGraph=new ModuleGraph();var blockedSource=blockedGraph.Add(ModuleKind.Load,6400,100);var blockedCard=blockedGraph.Add(ModuleKind.Resize,6100,100);var blockedTarget=blockedGraph.Add(ModuleKind.Resize,5800,100);blockedGraph.Connect(blockedSource.Id,blockedTarget.Id,"image");
            typeof(ModuleWindow).GetField("graph",moduleFlags)!.SetValue(moduleWindow,blockedGraph);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);var blockedRoute=FlattenWire(VisibleWires().Single());
            Check(WiresAvoidCards(blockedGraph) && ConnectionsUseVisibleSockets(blockedGraph) && InsertButtonsLeaveWireVisible(blockedGraph) && blockedRoute.Any(point=>point.Y<blockedCard.Y-8 || point.Y>blockedCard.Y+124+8),"a backward wire blocked by a node in the same row takes a complete clear detour and remains attached to both socket endpoints");
            typeof(ModuleWindow).GetField("graph",moduleFlags)!.SetValue(moduleWindow,moduleGraph);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            Check(ModuleIcons.BackgroundColor(visualNode.Kind) is null && ((SolidColorBrush)sourceShape.Fill).Color==((SolidColorBrush)app.FindResource("GraphSourceImage")).Color,"source nodes use the reference soft category palette, not a heavy rectangular card");
            var multiInputNode=moduleGraph.Add(ModuleKind.Compare,2450,500);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            var multiCard=(System.Windows.Controls.Border)nodeLayer.Children[^1];var multiVisual=(System.Windows.Controls.Grid)multiCard.Child;var multiLayout=(System.Windows.Controls.Grid)multiVisual.Children[0];
            Check(nodeShapes[multiInputNode.Id] is System.Windows.Shapes.Polygon polygon && polygon.Points.Count==6 && multiLayout.Children.OfType<System.Windows.Controls.StackPanel>().Any(stack=>stack.Children.OfType<System.Windows.Controls.TextBlock>().Any(text=>text.Text=="مقایسه دو طرح")),"multi-input comparison nodes use a polygon icon well and keep their title beside the icon");
            moduleGraph.Remove(multiInputNode.Id);selectedModuleField.SetValue(moduleWindow,visualNode.Id);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);nodeVisual=(System.Windows.Controls.Border)nodeLayer.Children[0];sourceShape=nodeShapes[visualNode.Id];
            var polygonGraph=new ModuleGraph();var polygonSourceA=polygonGraph.Add(ModuleKind.Load,7800,100);var polygonSourceB=polygonGraph.Add(ModuleKind.Load,7800,430);var polygonTarget=polygonGraph.Add(ModuleKind.Compare,8250,265);polygonGraph.Connect(polygonSourceA.Id,polygonTarget.Id,"first");polygonGraph.Connect(polygonSourceB.Id,polygonTarget.Id,"second");
            graphField.SetValue(moduleWindow,polygonGraph);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            Check(WiresAvoidCards(polygonGraph) && ConnectionsUseVisibleSockets(polygonGraph) && VisibleWires().Length==2 && nodeShapes[polygonTarget.Id] is System.Windows.Shapes.Polygon,"both inputs of a polygon comparison node terminate on its sloped geometric outline and have aligned visible sockets");
            var wireLabels=wireLayer.Children.OfType<System.Windows.Controls.Border>().Where(border=>Equals(border.Tag,"wire-label")).ToArray();
            Check(wireLabels.Length==2 && wireLabels.Select(border=>((System.Windows.Controls.TextBlock)border.Child).Text).ToHashSet(StringComparer.Ordinal).SetEquals(new[]{"اول","دوم"}) && wireLabels.All(label=>{var bounds=new Rect(System.Windows.Controls.Canvas.GetLeft(label),System.Windows.Controls.Canvas.GetTop(label),label.DesiredSize.Width,label.DesiredSize.Height);return !polygonGraph.Nodes.Any(node=>bounds.IntersectsWith(new Rect(node.X,node.Y,258,124)));}),"multi-input connectors show readable port names beside their uninterrupted routes without covering nodes");
            graphField.SetValue(moduleWindow,moduleGraph);selectedModuleField.SetValue(moduleWindow,visualNode.Id);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);nodeVisual=(System.Windows.Controls.Border)nodeLayer.Children[0];sourceShape=nodeShapes[visualNode.Id];
            Check(moduleWindow.Icon is not null,"workspace window uses the new Jacquard executable icon");
            Check(moduleWindow.FindName("WorkspaceEmblem") is null,"the legacy oversized SAM watermark is absent from the canvas");
            var failedSet=(HashSet<Guid>)typeof(ModuleWindow).GetField("failedNodes",moduleFlags)!.GetValue(moduleWindow)!;visualNode.ImagePng=ModuleExecutor.EmbedImage(inputImage);visualNode.Configured=true;typeof(ModuleWindow).GetMethod("RenderSelection",moduleFlags)!.Invoke(moduleWindow,null);
            var nodeReasonMethod=typeof(ModuleWindow).GetMethod("NodeInvalidReason",moduleFlags,null,new[]{typeof(ModuleNode)},null)!;
            visualNode.ImagePng=string.Empty;Check(nodeReasonMethod.Invoke(moduleWindow,new object?[]{visualNode}) is string,"empty embedded source image is reported as invalid");
            visualNode.ImagePng="%%%not-base64%%%";Check(nodeReasonMethod.Invoke(moduleWindow,new object?[]{visualNode}) is string reason && reason.Contains("Base64"),"malformed embedded Base64 is reported before execution");
            visualNode.ImagePng=ModuleExecutor.EmbedImage(inputImage);
            var sourceStroke=(SolidColorBrush)sourceShape.Stroke;
            Check(sourceStroke.Color==((SolidColorBrush)app.FindResource("GraphSelection")).Color && sourceShape.StrokeThickness==3.5 && sourceShape.Effect is not null,"selected source node uses a cobalt focus ring and restrained glow");
            failedSet.Add(visualNode.Id);typeof(ModuleWindow).GetMethod("RenderSelection",moduleFlags)!.Invoke(moduleWindow,null);var failedFrame=(SolidColorBrush)sourceShape.Stroke;
            Check(failedFrame.Color==Color.FromRgb(0xE5,0x4C,0x5E) && failedFrame.HasAnimatedProperties && sourceShape.Effect is not null,"failed node has an animated coral error ring while preserving selection focus");
            var alertToggle=(System.Windows.Controls.Primitives.ToggleButton)moduleWindow.FindName("AlertAnimations");alertToggle.IsChecked=false;typeof(ModuleWindow).GetMethod("RenderSelection",moduleFlags)!.Invoke(moduleWindow,null);
            Check(((SolidColorBrush)sourceShape.Stroke).Color==Color.FromRgb(0xE5,0x4C,0x5E) && !((SolidColorBrush)sourceShape.Stroke).HasAnimatedProperties,"blink can be disabled while retaining the error ring");alertToggle.IsChecked=true;
            typeof(ModuleWindow).GetMethod("Invalidate",moduleFlags)!.Invoke(moduleWindow,new object?[]{visualNode.Id});Check(!failedSet.Contains(visualNode.Id) && !visualNode.Configured,"editing the affected path clears its error and stale result status");typeof(ModuleWindow).GetMethod("RenderSelection",moduleFlags)!.Invoke(moduleWindow,null);
            var nodeContents=(System.Windows.Controls.Grid)nodeVisual.Child;var nodeLayout=(System.Windows.Controls.Grid)nodeContents.Children[0];var glyphWell=nodeLayout.Children.OfType<System.Windows.Controls.Grid>().Single();
            Check(glyphWell.Children.OfType<System.Windows.Shapes.Path>().Count()==1 && glyphWell.Children.OfType<System.Windows.Controls.Image>().Count()==0 && nodeLayout.Children.OfType<System.Windows.Controls.StackPanel>().Any(stack=>stack.Children.OfType<System.Windows.Controls.TextBlock>().Any()),"module nodes keep the supplied SVG icon inside the shape and render the title beside it");
            bool connected=(bool)typeof(ModuleWindow).GetMethod("ConnectNodes",moduleFlags)!.Invoke(moduleWindow,new object?[]{moduleGraph.Nodes[0],addedResize,"image"})!;
            Check(connected && moduleGraph.Edges.Any(e => e.From == moduleGraph.Nodes[0].Id && e.To == addedResize.Id && e.Port == "image"), "node-to-node connection creates a real compatible branch");
            var selectedEdge=moduleGraph.Edges.Single(e=>e.To==addedResize.Id && e.Port=="image");
            typeof(ModuleWindow).GetField("selectedWire",moduleFlags)!.SetValue(moduleWindow,selectedEdge);
            typeof(ModuleWindow).GetMethod("DeleteSelection",moduleFlags)!.Invoke(moduleWindow,null);
            Check(!moduleGraph.Edges.Contains(selectedEdge) && moduleGraph.Nodes.Contains(addedResize), "deleting a selected wire leaves the connected nodes intact");
            var resultsField=typeof(ModuleWindow).GetField("results",moduleFlags)!;var previousResults=resultsField.GetValue(moduleWindow);
            var aiGraph=new ModuleGraph();var aiSource=aiGraph.Add(ModuleKind.Load,0,0);aiSource.ImagePng=ModuleExecutor.EmbedImage(inputImage);var aiNode=aiGraph.Add(ModuleKind.AiEdit,250,0);aiNode.AiPrompt="Preserve the woven texture.";aiNode.AiResultPng=ModuleExecutor.EmbedImage(inputImage);aiNode.AiInputHash=ModuleExecutor.ImageFingerprint(inputImage);aiNode.AiPromptHash=ModuleGraph.LegacyAiPromptHash(aiNode.AiPrompt);aiNode.Configured=true;aiGraph.Connect(aiSource.Id,aiNode.Id,"image");
            graphField.SetValue(moduleWindow,aiGraph);resultsField.SetValue(moduleWindow,new Dictionary<Guid,ModuleValue>{{aiSource.Id,new ModuleValue(ModuleData.Image,inputImage)}});failedSet.Clear();
            Check(nodeReasonMethod.Invoke(moduleWindow,new object?[]{aiNode}) is null && ModuleExecutor.Run(aiGraph,aiNode.Id)[aiNode.Id].Image is not null,"legacy AI node accepts and evaluates its saved image locally without contacting a provider");
            var currentAiHash=aiNode.AiInputHash!;aiNode.AiInputHash=currentAiHash[..^1]+(currentAiHash[^1]=='0'?"1":"0");
            Check(nodeReasonMethod.Invoke(moduleWindow,new object?[]{aiNode}) is string aiReason && aiReason.Contains("تصویر ورودی تغییر کرده"),"AI node flags results whose input fingerprint is stale");
            graphField.SetValue(moduleWindow,moduleGraph);resultsField.SetValue(moduleWindow,previousResults);failedSet.Clear();
            var advisorEditorGraph=new ModuleGraph();var advisorEditorNode=advisorEditorGraph.Add(ModuleKind.AiAdvisor,0,0);
            graphField.SetValue(moduleWindow,advisorEditorGraph);selectedModuleField.SetValue(moduleWindow,advisorEditorNode.Id);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);typeof(ModuleWindow).GetMethod("Inspect",moduleFlags)!.Invoke(moduleWindow,null);
            var advisorOptions=moduleInspector.Children.OfType<System.Windows.Controls.StackPanel>().Single(panel=>Equals(panel.Tag,"module-options"));var advisorPromptField=advisorOptions.Children.OfType<System.Windows.Controls.TextBox>().Single();
            Check(advisorPromptField.Text==AiDesignAdvisor.DefaultPrompt && advisorPromptField.MaxLength==4000 && advisorPromptField.AcceptsReturn,"FCC advisor inspector shows a multiline, bounded, editable default prompt without requiring an image connection");
            advisorPromptField.Text="پرسش آزمایشیِ بدون تصویر";Check(advisorEditorNode.AiPrompt==advisorPromptField.Text,"editing the FCC prompt persists it on the selected graph node");
            graphField.SetValue(moduleWindow,moduleGraph);selectedModuleField.SetValue(moduleWindow,visualNode.Id);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);typeof(ModuleWindow).GetMethod("Inspect",moduleFlags)!.Invoke(moduleWindow,null);
            var cropDialog=new GraphCropWindow(inputImage,cropNode.Crop,inputHash); var cropRoot=(System.Windows.Controls.DockPanel)cropDialog.Content; var cropToolbar=(System.Windows.Controls.WrapPanel)cropRoot.Children[0];
            var applyCrop=cropToolbar.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Content,"اعمال تنظیمات و بستن"));
            cropDialog.Loaded+=(_,_)=>cropDialog.Dispatcher.BeginInvoke(new Action(()=>applyCrop.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent))));
            Check(cropDialog.ShowDialog()==true && cropDialog.Result==cropNode.Crop, "crop window commits the current boundary on Apply");
            var graphEditor=new MainWindow(); graphEditor.ConfigureModuleEditor(ModuleKind.Colors,editing);
            Check(((System.Windows.Controls.Grid)graphEditor.FindName("Navigation")).Visibility==System.Windows.Visibility.Collapsed && ((System.Windows.Controls.Button)graphEditor.FindName("ModuleApplyButton")).Visibility==System.Windows.Visibility.Visible, "graph color editor opens legacy palette UI with apply and without navigation");
            graphEditor.Close();
            var weaveEditorWindow=new MainWindow(); weaveEditorWindow.ConfigureWeaveModuleEditor(PatternLibrary.Presets[0].Pattern,"test weave");
            var weaveGallery=(System.Windows.Controls.ListBox)weaveEditorWindow.FindName("BankList"); Check(weaveGallery.ItemTemplate==app.FindResource("WeaveGalleryItem") && weaveGallery.ItemsPanel==app.FindResource("WeaveGalleryPanel"), "legacy bank uses compact weave previews");
            var weaveGrid=(WeaveEditor)weaveEditorWindow.FindName("WeaveCanvas"); weaveGrid.ApplyHelper("invert"); var expectedWeave=weaveGrid.Snapshot();
            var waitTicks=0; var busyField=typeof(MainWindow).GetField("busy",moduleFlags)!; var applyTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(20) };
            applyTimer.Tick+=(_,_)=>{ if (++waitTicks > 1000) { applyTimer.Stop(); weaveEditorWindow.Close(); return; } if (!(bool)busyField.GetValue(weaveEditorWindow)!) { applyTimer.Stop(); ((System.Windows.Controls.Button)weaveEditorWindow.FindName("ModuleApplyButton")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); } }; applyTimer.Start();
            Check(weaveEditorWindow.ShowDialog()==true && weaveEditorWindow.ModuleWeaveResult!.Values.SequenceEqual(expectedWeave.Values) && weaveEditorWindow.ModuleWeaveName=="test weave", "full legacy weave designer applies edited pattern to the graph");

            // Exercise the actual card action and connected upstream evaluation, not only the dialog constructor.
            moduleGraph.Nodes[0].ImagePng=ModuleExecutor.EmbedImage(b.Image);
            var liveCrop=moduleGraph.Add(ModuleKind.Crop,850,650); moduleGraph.Connect(moduleGraph.Nodes[0].Id,liveCrop.Id,"image");
            typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null); moduleWindow.Show(); moduleWindow.UpdateLayout();
            var libraryScroll=(System.Windows.Controls.ScrollViewer)moduleWindow.FindName("ModuleLibraryScroll");
            var displayedCards=moduleLibrary.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().SelectMany(group=>group.Children.OfType<System.Windows.Controls.Border>()).Where(card=>Equals(card.Tag,"module-tile")).ToArray();
            Check(displayedCards.All(card=>card.ActualWidth>64 && Math.Abs(card.ActualWidth-card.ActualHeight)<1) && displayedCards.Select(card=>Math.Round(card.ActualWidth)).Distinct().Count()==1,"all visible module cards retain one shared square size after responsive layout");
            var libraryDown=(System.Windows.Controls.Button)moduleWindow.FindName("LibraryScrollDownButton");
            var libraryUp=(System.Windows.Controls.Button)moduleWindow.FindName("LibraryScrollUpButton");
            double libraryOffset=libraryScroll.VerticalOffset;
            libraryDown.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));moduleWindow.UpdateLayout();
            double advancedLibraryOffset=libraryScroll.VerticalOffset;
            libraryUp.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));moduleWindow.UpdateLayout();
            Check(libraryScroll.ScrollableHeight>0 && advancedLibraryOffset>libraryOffset && libraryScroll.VerticalOffset<advancedLibraryOffset && libraryUp.Visibility==System.Windows.Visibility.Hidden,"library arrows page through overflowing module tiles without showing a scrollbar");
            var graphScroll=(System.Windows.Controls.ScrollViewer)moduleWindow.FindName("GraphScroll");var graphCanvas=(System.Windows.Controls.Canvas)moduleWindow.FindName("GraphCanvas");
            var savedGraph=graphField.GetValue(moduleWindow);
            graphField.SetValue(moduleWindow,new ModuleGraph());typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);moduleWindow.UpdateLayout();
            bool compactEmptyCanvas=graphScroll.ScrollableWidth<1 && graphScroll.ScrollableHeight<1;
            var overflowGraph=new ModuleGraph();overflowGraph.Add(ModuleKind.BlankDesign,5000,4000);graphField.SetValue(moduleWindow,overflowGraph);
            typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);moduleWindow.UpdateLayout();
            bool overflowScrollAppears=graphScroll.ScrollableWidth>1 && graphScroll.ScrollableHeight>1;double overflowCanvasWidth=graphCanvas.Width;
            graphField.SetValue(moduleWindow,savedGraph);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            graphScroll.ScrollToHorizontalOffset(0);graphScroll.ScrollToVerticalOffset(0);moduleWindow.UpdateLayout();
            Check(compactEmptyCanvas && overflowScrollAppears && overflowCanvasWidth>5000,"workspace canvas grows only for off-screen modules, so scrollbars appear on overflow");
            bool cropOpened=false,cropLoaded=false; int cropTicks=0; var cropTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(20) };
            cropTimer.Tick+=(_,_)=>{
                var opened=app.Windows.OfType<GraphCropWindow>().FirstOrDefault(w=>w.IsVisible); if(opened is null) { if(++cropTicks>300) cropTimer.Stop(); return; }
                cropOpened=true; var toolbar=(System.Windows.Controls.WrapPanel)((System.Windows.Controls.DockPanel)opened.Content).Children[0];
                var apply=toolbar.Children.OfType<System.Windows.Controls.Button>().Single(x=>Equals(x.Content,"اعمال تنظیمات و بستن"));
                if(apply.IsEnabled || ++cropTicks>300) { cropLoaded=apply.IsEnabled; cropTimer.Stop(); opened.DialogResult=false; }
            };
            cropTimer.Start(); var liveCard=(System.Windows.Controls.Border)nodeLayer.Children[nodeLayer.Children.Count-1]; var liveInner=(System.Windows.Controls.Grid)liveCard.Child;
            var editMenu=liveCard.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(x=>Equals(x.Header,"تنظیمات ماژول"));
            editMenu.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent)); cropTimer.Stop();
            Check(cropOpened && cropLoaded, "crop card button opens dialog and loads its connected input");
            bool inspectorDialogOpened=false,inspectorDialogHasMoved=false;int inspectorDialogTicks=0;
            var inspectorDialogTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(20)};
            inspectorDialogTimer.Tick+=(_,_)=>{
                var dialog=app.Windows.OfType<System.Windows.Window>().FirstOrDefault(w=>ReferenceEquals(w.Owner,moduleWindow) && w.IsVisible && w.Title=="طرح نقشه‌بیتی");
                if(dialog is null){if(++inspectorDialogTicks>300)inspectorDialogTimer.Stop();return;}
                inspectorDialogOpened=true;
                if(dialog.Content is System.Windows.Controls.DockPanel dialogRoot)
                {
                    var editorTitle=dialogRoot.Children.OfType<System.Windows.Controls.Border>().SingleOrDefault(border=>Equals(border.Tag,"module-editor-titlebar"));
                    var editorFooter=dialogRoot.Children.OfType<System.Windows.Controls.Border>().SingleOrDefault(border=>Equals(border.Tag,"module-editor-footer"));
                    var editorActions=editorFooter?.Child is System.Windows.Controls.Grid footerGrid?footerGrid.Children.OfType<System.Windows.Controls.StackPanel>().SingleOrDefault():null;
                    var editorButtons=editorActions?.Children.OfType<System.Windows.Controls.Button>().ToArray()??Array.Empty<System.Windows.Controls.Button>();
                    inspectorDialogHasMoved=inspectorPanel.Content is null && dialogRoot.Children.Contains(inspectorScroll) && dialog.WindowStyle==System.Windows.WindowStyle.None && editorTitle is not null && editorButtons.Length==3 && editorButtons.All(button=>button.MinHeight==40);
                }
                inspectorDialogTimer.Stop();dialog.DialogResult=false;
            };
            inspectorDialogTimer.Start();
            ((Task)typeof(ModuleWindow).GetMethod("EditModuleAsync",moduleFlags)!.Invoke(moduleWindow,new object?[]{moduleGraph.Nodes[0]})!).GetAwaiter().GetResult();
            inspectorDialogTimer.Stop();
            Check(inspectorDialogOpened && inspectorDialogHasMoved && inspectorPanel.Visibility==System.Windows.Visibility.Visible && ReferenceEquals(inspectorPanel.Content,inspectorScroll) && inspectorFrame.Visibility==System.Windows.Visibility.Visible,"module settings can open as a modal editor and return to the docked inspector afterward");
            // Actual unconnected design card -> dimensions dialog -> editor -> graph result.
            var liveSolo=moduleGraph.Add(ModuleKind.DesignEditor,1100,650);typeof(ModuleWindow).GetMethod("RenderGraph",moduleFlags)!.Invoke(moduleWindow,null);
            bool sawSetup=false,sawDesign=false;int soloTicks=0;var soloFrame=new System.Windows.Threading.DispatcherFrame();var soloTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(20)};
            soloTimer.Tick+=(_,_)=>{
                if(++soloTicks>600){soloTimer.Stop();soloFrame.Continue=false;return;}
                var setup=app.Windows.OfType<DesignBlankWindow>().FirstOrDefault(w=>w.IsVisible);if(setup is not null && !sawSetup){sawSetup=true;var root=(System.Windows.Controls.DockPanel)setup.Content;var form=(System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)root.Children[1]).Content;var fields=form.Children.OfType<System.Windows.Controls.TextBox>().ToArray();fields[0].Text="12";fields[1].Text="8";fields[2].Text="40";fields[3].Text="20";((System.Windows.Controls.WrapPanel)root.Children[0]).Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"ایجاد صفحه")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));return;}
                var editor=app.Windows.OfType<DesignEditorWindow>().FirstOrDefault(w=>w.IsVisible);if(editor is not null && !sawDesign){sawDesign=true;((System.Windows.Controls.WrapPanel)((System.Windows.Controls.DockPanel)editor.Content).Children[0]).Children.OfType<System.Windows.Controls.Button>().Single(button=>Equals(button.Content,"اعمال و بستن")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));return;}
                if(liveSolo.DesignStandalone && liveSolo.DesignEditDocument is not null && !(bool)typeof(ModuleWindow).GetField("busy",moduleFlags)!.GetValue(moduleWindow)!){soloTimer.Stop();soloFrame.Continue=false;}
            };
            var soloOldContext=System.Threading.SynchronizationContext.Current;System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
            try{soloTimer.Start();var soloCard=(System.Windows.Controls.Border)nodeLayer.Children[nodeLayer.Children.Count-1];soloCard.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(x=>Equals(x.Header,"تنظیمات ماژول")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));if(soloFrame.Continue)System.Windows.Threading.Dispatcher.PushFrame(soloFrame);}finally{soloTimer.Stop();System.Threading.SynchronizationContext.SetSynchronizationContext(soloOldContext);}
            Check(sawSetup && sawDesign && liveSolo.DesignStandalone && liveSolo.DesignWidth==12 && liveSolo.DesignHeight==8 && liveSolo.DesignWeftDensity==20 && ModuleExecutor.Run(moduleGraph,liveSolo.Id)[liveSolo.Id].Image!.PixelWidth==12,"unconnected design card creates a white project canvas and stores requested density");
            typeof(ModuleWindow).GetField("dirty",moduleFlags)!.SetValue(moduleWindow,false);
            var drawingSurfaceType = typeof(VectorEditorWindow).Assembly.GetType("JacquardStudio.DrawingSurface", true)!;
            var drawingSurface = (System.Windows.FrameworkElement)Activator.CreateInstance(drawingSurfaceType, true)!;
            Check(RenderOptions.GetEdgeMode(drawingSurface) == EdgeMode.Aliased && RenderOptions.GetBitmapScalingMode(drawingSurface) == BitmapScalingMode.NearestNeighbor && TextOptions.GetTextRenderingMode(drawingSurface) == TextRenderingMode.Aliased, "live vector canvas uses aliased edges and text with nearest-neighbor bitmap scaling");
            var progressWindowType = typeof(ReleaseUpdater).Assembly.GetType("JacquardStudio.UpdateProgressWindow", true)!;
            var progressWindow = (System.Windows.Window)Activator.CreateInstance(progressWindowType, new object[] { moduleWindow })!;
            var progressFlags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var cancelButton = (System.Windows.Controls.Button)progressWindowType.GetField("cancelButton", progressFlags)!.GetValue(progressWindow)!;
            var progressToken = (CancellationToken)progressWindowType.GetProperty("CancellationToken")!.GetValue(progressWindow)!;
            cancelButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(progressToken.IsCancellationRequested && !cancelButton.IsEnabled && ((System.Windows.Controls.TextBlock)progressWindowType.GetField("stageText", progressFlags)!.GetValue(progressWindow)!).Text == "در حال لغو درخواست…", "updater progress window cancels its request and shows cleanup status");
            progressWindowType.GetMethod("ShowCancelled")!.Invoke(progressWindow, null);
            Check(((System.Windows.Controls.TextBlock)progressWindowType.GetField("stageText", progressFlags)!.GetValue(progressWindow)!).Text == "دریافت لغو شد" && cancelButton.Content as string == "بستن", "updater displays a dismissible cancelled result");
            progressWindow.Close(); moduleWindow.Close();
            Check(AppVersion.Display == "052.1.1.3", "requested final v052.1.1.3 version is read from version.txt");
            Check(ReleaseUpdater.CompareVersions("044.0.0.0-a2", "044.0.0.0-a1") > 0 && ReleaseUpdater.CompareVersions("044.0.0.0", "044.0.0.0-a2") > 0, "release updater orders prerelease and final versions");
            Check(ReleaseUpdater.CompareVersions("052.1.1.3", "051.1.1.2") > 0 && ReleaseUpdater.CompareVersions("052.1.1.3", "052.1.1.3-a1") > 0 && ReleaseUpdater.CompareVersions("044.0.0.0-a2", "044.0.0.0-a2") == 0, "release updater orders the requested v052 final build above v051");
            var paletteRows = indexedSession.Palette!.Colors.Select((c,i) => new PaletteEntry { Index=i, ColorCode=$"#{c:X6}", PixelCount=indexedSession.Palette.Counts[i], Percent=100d*indexedSession.Palette.Counts[i]/256, Brush=new SolidColorBrush(Color.FromRgb((byte)(c>>16),(byte)(c>>8),(byte)c)) }).ToArray();
            var paletteSheet = PaletteImage.Render(paletteRows,false); Check(paletteSheet.PixelWidth > 1000 && paletteSheet.PixelHeight > 2000, "palette sheet fits all 256 entries across columns");
            string paletteFile = Path.Combine(dir,"palette.png"); PaletteImage.Save(paletteSheet,paletteFile,Array.Empty<string>()); Check(ImageLoader.Load(paletteFile,0).Image.PixelWidth == paletteSheet.PixelWidth, "palette PNG opens at correct dimensions"); Expect<IOException>(() => PaletteImage.Save(paletteSheet,paletteFile,new[]{paletteFile}));
            var reportEntries = bankSession.Palette!.Colors.Select((color, index) => { var e = new PaletteEntry { Index = index, ColorCode = $"#{color:X6}", PixelCount = bankSession.Palette.Counts[index], Percent = 100d * bankSession.Palette.Counts[index] / bankSession.Palette.Indices.Length, Brush = new SolidColorBrush(Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color)) }; if (bankSession.Patterns[index] is { } p) e.Restore("sample", p); return e; }).ToArray();
            var fullEntries = fullProject.Palette!.Colors.Select((color, index) => { var e = new PaletteEntry { Index = index, ColorCode = $"#{color:X6}", PixelCount = fullProject.Palette.Counts[index], Percent = 100d * fullProject.Palette.Counts[index] / fullProject.Palette.Indices.Length, Brush = new SolidColorBrush(Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color)) }; e.Restore("sample", fullProject.Patterns[index]!); return e; }).ToArray();
            var fullMap = MachineComposer.Compose(fullProject.PatternPreview!, new MachineSetup("2", "1", edgeLeft, edgeRight, "left", "right", AbsoluteLayout: true, TotalHooks: "54", DesignStart: "3"));
            var fullFabric = CompositionView.Fabric(fullMap); var fullAnalysis = DesignAnalysis.Analyze(DesignAnalysis.ReadBinary(fullFabric), fullFabric.PixelWidth, fullFabric.PixelHeight);
            var fullPage = (System.Windows.Controls.Grid)DesignReport.CreatePage(fullProject, fullEntries, "پنجاه رنگ", null, false, machine: new MachineSetup("2", "1", edgeLeft, edgeRight), analysis: fullAnalysis, composition: fullMap);
            DesignReport.Render(fullPage);
            var reportBody = fullPage.Children.OfType<System.Windows.Controls.Grid>().Single(x => System.Windows.Controls.Grid.GetRow(x) == 3);
            var reportColumns = reportBody.Children.OfType<System.Windows.Controls.Grid>().Single();
            var reportRows = reportColumns.Children.OfType<System.Windows.Controls.StackPanel>().SelectMany(x => x.Children.OfType<System.Windows.Controls.Grid>()).ToArray();
            Check(reportRows.Length == 50 && reportRows.All(r => r.TransformToAncestor(fullPage).TransformBounds(new System.Windows.Rect(r.RenderSize)).Bottom <= fullPage.ActualHeight - 35), "all fifty report rows fit above footer with range section");
            var indexedEntries = indexedSession.Palette!.Colors.Select((color,index) => new PaletteEntry { Index=index, Brush=new SolidColorBrush(Color.FromRgb((byte)(color>>16),(byte)(color>>8),(byte)color)) }).ToArray();
            int reportedColors = 0; for (int pageNo=0;pageNo<6;pageNo++) { var colorPage=(System.Windows.Controls.Grid)DesignReport.CreatePage(indexedSession,indexedEntries,"256",null,true,palettePage:pageNo); DesignReport.Render(colorPage); var body=colorPage.Children.OfType<System.Windows.Controls.Grid>().Single(x => System.Windows.Controls.Grid.GetRow(x)==3); var cols=body.Children.OfType<System.Windows.Controls.Grid>().Single(); reportedColors += cols.Children.OfType<System.Windows.Controls.StackPanel>().Sum(x => x.Children.OfType<System.Windows.Controls.Grid>().Count()); }
            Check(reportedColors == 256, "all 256 palette entries appear on paginated report pages");
            Check(DesignReport.PersianDate(new DateTimeOffset(2024, 3, 20, 12, 0, 0, TimeSpan.Zero)) == "1403/01/01", "solar Hijri report date");
            Check(DesignReport.PersianDate(null).Contains("نامشخص"), "legacy creation date not invented");
            var reportImage = DesignReport.Render(DesignReport.CreatePage(bankSession, reportEntries, "نمونه", new DateTimeOffset(2024, 3, 20, 12, 0, 0, TimeSpan.Zero), false, machine: absolute, analysis: fabricStats, composition: positioned));
            Check(reportImage.PixelWidth == 1240 && reportImage.PixelHeight == 1754, "single A4 report renders");
            string reportPath = Path.Combine(dir, "report.pdf"); DesignReport.SavePdf(reportImage, reportPath, new[] {bmpPath});
            byte[] pdfBytes = File.ReadAllBytes(reportPath); string pdfText = System.Text.Encoding.Latin1.GetString(pdfBytes);
            Check(pdfText.StartsWith("%PDF-1.4") && pdfText.Contains("/Count 1") && pdfText.Contains("/DCTDecode") && pdfText.TrimEnd().EndsWith("%%EOF"), "single-page PDF created");
            Expect<IOException>(() => DesignReport.SavePdf(reportImage, reportPath, new[] {reportPath}));
            var stamped = new ProjectState(bankSession, "sample.bmp", "3", "2", "50", "Patterns", false, 1, bankSession.Patterns.Select(_ => (string?)"sample").ToArray(), new DateTimeOffset(2024, 3, 20, 12, 0, 0, TimeSpan.Zero));
            string datedPath = Path.Combine(dir, "dated.sam"); ProjectFile.Save(datedPath, stamped, new[] {bmpPath});
            Check(ProjectFile.Load(datedPath).CreatedAt == stamped.CreatedAt, "project creation timestamp retained");
            var reportIds = Enumerable.Range(1, 50).Select(x => x.ToString()).ToArray();
            var simulationPages = DesignReport.CreateSimulationPages(multiImage, multiSettings, reportIds, false);
            Check(simulationPages.Count == 2, "all weft yarn metadata is paginated");
            int totalYarnRows = 0; foreach (System.Windows.Controls.Grid yarnPage in simulationPages) { DesignReport.Render(yarnPage); var table = yarnPage.Children.OfType<System.Windows.Controls.Grid>().Single(x => System.Windows.Controls.Grid.GetRow(x) == 3); totalYarnRows += table.Children.OfType<System.Windows.Controls.StackPanel>().Sum(x => x.Children.OfType<System.Windows.Controls.Grid>().Count() - 1); }
            Check(totalYarnRows == 51, "yarn table includes warp and all fifty wefts");
            var secondPage = DesignReport.Render(simulationPages[0]); string multiPdf = Path.Combine(dir, "multi-report.pdf");
            DesignReport.SavePdf(new[]{reportImage, secondPage}, multiPdf, Array.Empty<string>());
            Check(System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(multiPdf)).Contains("/Count 2"), "multi-page simulation PDF");
            var pdfImport = ImageLoader.Load(multiPdf, 1); Check(pdfImport.Format == "PDF" && pdfImport.PageCount == 2 && pdfImport.PageIndex == 1, "PDF page rasterization");
            string compatibleAi = Path.Combine(dir, "compatible.ai"); File.Copy(multiPdf, compatibleAi); Check(ImageLoader.Load(compatibleAi, 0).Format == "AI (PDF compatible)", "PDF-compatible AI input");
            Expect<ArgumentOutOfRangeException>(() => ImageLoader.Load(multiPdf, 2));
            var polarityWindow = new Fabric3DWindow(crossingMap, new[]{"1"}, structure with { Weave = 0 }, true);
            var polarityRoot = (System.Windows.Controls.DockPanel)polarityWindow.Content; var polarityViewport = (HelixToolkit.Wpf.HelixViewport3D)polarityRoot.Children[3];
            var polarityGroup = (System.Windows.Media.Media3D.Model3DGroup)((System.Windows.Media.Media3D.ModelVisual3D)polarityViewport.Children[1]).Content!;
            System.Windows.Media.Media3D.MeshGeometry3D MeshAt(int i) => (System.Windows.Media.Media3D.MeshGeometry3D)((System.Windows.Media.Media3D.GeometryModel3D)polarityGroup.Children[i]).Geometry!;
            Check(MeshAt(0).Positions[0].Z < 0 && MeshAt(1).Positions[0].Z > 0 && MeshAt(2).Positions[16].Z > 0 && MeshAt(2).Positions[48].Z < 0, "3D geometry puts weft over black cells and warp over white cells"); polarityWindow.Close();
            var widePattern = new WeavePattern(33, 2, Enumerable.Repeat((byte)255, 66).ToArray());
            var wideWindow = new Fabric3DWindow(Fabric3DWindow.PatternBitmap(widePattern), Array.Empty<string>(), new SimulationSettings(), true, new[] { "#FF0000", "#0000FF" });
            var wideRoot = (System.Windows.Controls.DockPanel)wideWindow.Content; var paging = (System.Windows.Controls.StackPanel)wideRoot.Children[1];
            ((System.Windows.Controls.Button)paging.Children[1]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(((System.Windows.Controls.TextBlock)wideRoot.Children[0]).Text.Contains("33–33 of 33"), "3D page navigation reaches last column");
            var viewport3d = (HelixToolkit.Wpf.HelixViewport3D)wideRoot.Children[3]; double beforeFlip = ((System.Windows.Media.Media3D.PerspectiveCamera)viewport3d.Camera!).Position.Z;
            ((System.Windows.Controls.Button)paging.Children[4]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(beforeFlip > 0 && ((System.Windows.Media.Media3D.PerspectiveCamera)viewport3d.Camera!).Position.Z < 0, "3D front/back flips camera");
            var colorModel = (System.Windows.Media.Media3D.Model3DGroup)((System.Windows.Media.Media3D.ModelVisual3D)viewport3d.Children[1]).Content!;
            var row1 = (System.Windows.Media.Media3D.GeometryModel3D)colorModel.Children[1]; var row2 = (System.Windows.Media.Media3D.GeometryModel3D)colorModel.Children[2];
            var redMaterial = (System.Windows.Media.Media3D.DiffuseMaterial)((System.Windows.Media.Media3D.MaterialGroup)row1.Material!).Children[0];
            var blueMaterial = (System.Windows.Media.Media3D.DiffuseMaterial)((System.Windows.Media.Media3D.MaterialGroup)row2.Material!).Children[0];
            Check(((System.Windows.Media.SolidColorBrush)redMaterial.Brush).Color == Colors.Red && ((System.Windows.Media.SolidColorBrush)blueMaterial.Brush).Color == Colors.Blue, "3D preserves composite weft colors");
            var oldMesh = (System.Windows.Media.Media3D.MeshGeometry3D)((System.Windows.Media.Media3D.GeometryModel3D)colorModel.Children[0]).Geometry!; double diameterBefore = Math.Abs(oldMesh.Positions[0].X - oldMesh.Positions[4].X);
            var controls3d = (System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)wideRoot.Children[2]).Content; var countInput = controls3d.Children.OfType<System.Windows.Controls.TextBox>().First(); countInput.Text = "120";
            var apply3d = controls3d.Children.OfType<System.Windows.Controls.Button>().Single(x => x.Content as string == "Apply settings"); apply3d.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var newModel = (System.Windows.Media.Media3D.Model3DGroup)((System.Windows.Media.Media3D.ModelVisual3D)viewport3d.Children[1]).Content!; var newMesh = (System.Windows.Media.Media3D.MeshGeometry3D)((System.Windows.Media.Media3D.GeometryModel3D)newModel.Children[0]).Geometry!;
            Check(Math.Abs(newMesh.Positions[0].X - newMesh.Positions[4].X) > diameterBefore * 1.9, "3D geometry responds to yarn count"); wideWindow.Close();
            var overviewWindow = new Fabric3DWindow(overview.Image, overview.RowWefts, multiSettings with { Weave = 0, Mode = 2 }, true, overview: overview);
            var overviewRoot = (System.Windows.Controls.DockPanel)overviewWindow.Content; var overviewBar = (System.Windows.Controls.StackPanel)overviewRoot.Children[1];
            using (var watchdog3d = new System.Threading.Timer(_ => { Console.Error.WriteLine("3D capture timed out"); Environment.Exit(1); }, null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan))
            {
                overviewWindow.ContentRendered += (_, _) => ((System.Windows.Controls.Button)overviewBar.Children[5]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check(overviewWindow.ShowDialog() == true && overviewWindow.Captured is { PixelWidth: > 1, PixelHeight: > 1, IsFrozen: true } && overviewWindow.CapturedSettings!.Mode == 2, "3D overview captures an actual viewport and settings");
                var captured = overviewWindow.Captured!; int captureStride = captured.PixelWidth * 4; var capturedBytes = new byte[captureStride * captured.PixelHeight]; captured.CopyPixels(capturedBytes, captureStride, 0);
                Check(Enumerable.Range(0, capturedBytes.Length / 4).Select(i => BitConverter.ToInt32(capturedBytes, i * 4)).Distinct().Take(16).Count() >= 16, "3D viewport capture contains rendered scene rather than a blank bitmap");
            }
            var detailWindow = new Fabric3DWindow(whiteMap, new[]{"1","2"}, multiSettings with { Weave = 0 }, false);
            Check(detailWindow.FontFamily.Source.Contains("Vazirmatn"), "3D window uses project font");
            Check(detailWindow.Content is System.Windows.Controls.DockPanel, "Helix 3D detail window builds bounded geometry");
            var guide = new GuideWindow(false); Check(guide.Content is System.Windows.Controls.Grid && guide.Title.Contains("راهنمای"), "illustrated in-app guide loads with navigation");
            var window = new MainWindow();
            Check(window.FindName("SnackbarPresenter") is Wpf.Ui.Controls.SnackbarPresenter, "main window registers a WPF-UI snackbar presenter");
            Check(window.FontFamily.Source.Contains("Vazirmatn"), "embedded font selected in main window");
            var pngWindow = new MainWindow(); var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            var priorContext = System.Threading.SynchronizationContext.Current;
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
            try
            {
                var loadPng = typeof(MainWindow).GetMethod("LoadAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                using var watchdog = new System.Threading.Timer(_ => { Console.Error.WriteLine("PNG UI loading timed out"); Environment.Exit(1); }, null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
                var loadingPng = (Task)loadPng.Invoke(pngWindow, new object[] { alphaPath, 0, false })!; var frame = new System.Windows.Threading.DispatcherFrame();
                loadingPng.ContinueWith(_ => dispatcher.BeginInvoke(new Action(() => frame.Continue = false)), TaskScheduler.Default);
                System.Windows.Threading.Dispatcher.PushFrame(frame); loadingPng.GetAwaiter().GetResult();
                var loadedSession = (WorkflowSession?)typeof(MainWindow).GetField("session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(pngWindow);
                Check(loadedSession?.Resized?.PixelWidth == 4, "transparent PNG opens through the main window without crashing");
                loadedSession!.ApplyColors(256,12); var mainType = typeof(MainWindow); var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                mainType.GetMethod("RebuildPaletteEntries", flags)!.Invoke(pngWindow, new object?[] { null, null, -1 });
                var stageField = mainType.GetField("stage", flags)!; stageField.SetValue(pngWindow, Enum.Parse(stageField.FieldType, "Colors")); mainType.GetMethod("ShowStage", flags)!.Invoke(pngWindow, null);
                var paletteList = (System.Windows.Controls.ListView)pngWindow.FindName("ColorPaletteList"); var highlightButton = new System.Windows.Controls.Button { DataContext = paletteList.Items[0] };
                var highlightMethod = mainType.GetMethod("HighlightColor_Click", flags)!; highlightMethod.Invoke(pngWindow, new object[] { highlightButton, new System.Windows.RoutedEventArgs() });
                var highlightField = mainType.GetField("colorHighlight", flags)!; var highlightFrame = new System.Windows.Threading.DispatcherFrame();
                var highlightTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) }; highlightTimer.Tick += (_, _) => { if (highlightField.GetValue(pngWindow) is not null) { highlightTimer.Stop(); highlightFrame.Continue = false; } }; highlightTimer.Start(); System.Windows.Threading.Dispatcher.PushFrame(highlightFrame);
                Check(ReferenceEquals(((System.Windows.Controls.Image)pngWindow.FindName("PreviewImage")).Source, highlightField.GetValue(pngWindow)), "color highlight icon updates only the preview");
                highlightMethod.Invoke(pngWindow, new object[] { highlightButton, new System.Windows.RoutedEventArgs() });
                Check(highlightField.GetValue(pngWindow) is null && ReferenceEquals(((System.Windows.Controls.Image)pngWindow.FindName("PreviewImage")).Source, loadedSession.ColorPreview), "second icon click restores unmodified color preview");
                var paletteView = (System.Windows.Data.ListCollectionView)paletteList.ItemsSource; paletteView.SortDescriptions.Add(new System.ComponentModel.SortDescription(nameof(PaletteEntry.ColorNumber), System.ComponentModel.ListSortDirection.Descending));
                 mainType.GetMethod("ApplyColorRegionSelection", flags)!.Invoke(pngWindow, new object[] { loadedSession.Palette!, new System.Windows.Point(10,0), new System.Windows.Point(29,9), 40d, 10d });
                var expectedSelection = loadedSession.Palette!.Indices.Skip(1).Take(2).Select(x => (int)x).Distinct().Order().ToArray();
                Check(paletteList.SelectedItems.OfType<PaletteEntry>().Select(x => x.Index).Order().SequenceEqual(expectedSelection), "image region selects correct palette rows after sorting");
                mainType.GetField("allowClose", flags)!.SetValue(pngWindow, true); pngWindow.Close();
            }
            finally { System.Threading.SynchronizationContext.SetSynchronizationContext(priorContext); }
            var pendingTotal = (System.Windows.Controls.TextBox)window.FindName("TotalHooksInput"); pendingTotal.Text = "۳۰";
            var readSetup = typeof(MainWindow).GetMethod("ReadMachineSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            Check(((MachineSetup)readSetup.Invoke(window, null)!).TotalHooks == "" && window.FindName("ApplyWeftButton") is System.Windows.Controls.Button, "typing weft draft does not apply it");
            var loadMachineSettings = typeof(MainWindow).GetMethod("LoadMachineSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            loadMachineSettings.Invoke(window, new object?[] { absolute, null });
            Check(((System.Windows.Controls.TextBox)window.FindName("DesignStartInput")).Text == "21" && ((System.Windows.Controls.TextBox)window.FindName("WeftStartInput")).Text == "2", "old zero-based applied locations display without changing the stored map");
            var loadSimSettings = typeof(MainWindow).GetMethod("LoadSimulationSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            loadSimSettings.Invoke(window, new object?[] { multiSettings });
            Check(((System.Windows.Controls.StackPanel)window.FindName("SimulationWeftRows")).Children.Count == 3, "simulation editor has exactly the applied weft count");
            var rowControls = ((System.Windows.Controls.StackPanel)window.FindName("SimulationWeftRows")).Children.OfType<System.Windows.Controls.StackPanel>().First();
            Check(rowControls.Children.OfType<ColorSwatch>().Any() && rowControls.Children.OfType<System.Windows.Controls.TextBlock>().Last().Text.Contains("mm") && ((System.Windows.Controls.TextBlock)window.FindName("SimulationWarpGeometry")).Text.Contains("mm"), "simulation displays swatches and computed diameters and gaps");
            string machineWeftStartBeforePreset=((System.Windows.Controls.TextBox)window.FindName("WeftStartInput")).Text;
            ((System.Windows.Controls.Button)window.FindName("SimulationReferencePreset")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var readSimulationSettings=typeof(MainWindow).GetMethod("ReadSimulationSettings",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;var uiReferencePreset=(SimulationSettings)readSimulationSettings.Invoke(window,null)!;
            Check(uiReferencePreset.WarpColor==FabricSimulation.ReferenceWarpColor && uiReferencePreset.Weave==1 && uiReferencePreset.Mode==1 && uiReferencePreset.Wefts!.Length==3 && uiReferencePreset.Wefts.All(y=>y.Color==FabricSimulation.ReferenceWeftColor) && ((System.Windows.Controls.TextBox)window.FindName("WeftStartInput")).Text==machineWeftStartBeforePreset, "main simulation preset updates applied wefts without modifying machine setup");
            ((System.Windows.Controls.TextBox)window.FindName("WeftStartInput")).Text = "۱";
            var readDraft = typeof(MainWindow).GetMethod("ReadWeftDraft", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            Check(((WeftSettings)readDraft.Invoke(window, null)!).WeftStart == "0", "first displayed weft maps to actual first physical hook");
            var cardEntry = new PaletteEntry(); cardEntry.Restore("card", new WeavePattern(2,2,new byte[]{0,255,255,0}));
            cardEntry.ShowGrid = false; Check(ReferenceEquals(cardEntry.DisplayPatternPreview, cardEntry.PatternPreview), "pattern card hides grid");
            cardEntry.ShowGrid = true; Check(ReferenceEquals(cardEntry.DisplayPatternPreview, cardEntry.PatternGridPreview), "pattern card displays grid");
            cardEntry.Restore("wide", new WeavePattern(200, 2, Enumerable.Repeat((byte)0, 400).ToArray()));
            Check(cardEntry.PatternGridPreview is System.Windows.Media.DrawingImage && cardEntry.PatternPreview!.PixelWidth == 200, "large weave card uses bounded major grid lines without altering bitmap");
            var nav = (System.Windows.Controls.Grid)window.FindName("Navigation");
            var settings = (System.Windows.FrameworkElement)window.FindName("SettingsBorder");
            Check(window.FindName("CompositeButton") is System.Windows.Controls.Button && window.FindName("Bank3DButton") is System.Windows.Controls.Button && window.FindName("Editor3DButton") is System.Windows.Controls.Button && window.FindName("SimulationMode") is System.Windows.Controls.ComboBox && window.FindName("SimulationReferencePreset") is System.Windows.Controls.Button, "3D and red/ivory reference preset are available in design and simulation");
            Check(System.Windows.Controls.Grid.GetRow((System.Windows.FrameworkElement)window.FindName("WeftStepButton")) == 5 && System.Windows.Controls.Grid.GetRow((System.Windows.FrameworkElement)window.FindName("SimulationStepButton")) == 8 && System.Windows.Controls.Grid.GetRow((System.Windows.FrameworkElement)window.FindName("MachineStepButton")) == 9 && window.FindName("HelpButton") is System.Windows.Controls.Button, "workflow stages are ordered vertically and in-app help remains available");
            var workflowRoot = (System.Windows.Controls.Grid)window.FindName("WorkflowRoot");
            Check(nav.FlowDirection == System.Windows.FlowDirection.RightToLeft && System.Windows.Controls.Grid.GetColumn(nav) == 0 && workflowRoot.FlowDirection == System.Windows.FlowDirection.LeftToRight && System.Windows.Controls.Grid.GetColumn(settings) == 2 && window.FindName("OpenStageLabel") is System.Windows.Controls.TextBlock, "left workflow sidebar, central canvas, and right settings panel use the intended reading directions");
            var list = (System.Windows.Controls.ListView)window.FindName("ColorPaletteList");
            Check(list.View is System.Windows.Controls.GridView grid && grid.Columns.Count == 6, "color statistics table includes number, lock and highlight columns");
            Check(list.SelectionMode == System.Windows.Controls.SelectionMode.Multiple, "colors can be selected directly without modifier keys");
            list.ItemsSource = new[] { new PaletteEntry { ColorCode = "#000000" }, new PaletteEntry { ColorCode = "#FFFFFF" } };
            list.SelectedItems.Add(list.Items[0]); list.SelectedItems.Add(list.Items[1]);
            Check(list.SelectedItems.Count == 2, "two colors can be selected at once");
            Check(window.FindName("BankWorkspace") is System.Windows.FrameworkElement && window.FindName("WeaveCanvas") is WeaveEditor && window.FindName("BankButton") is System.Windows.Controls.Button, "embedded weave bank and drawing section");
            Check(window.FindName("SaveProjectAsButton") is System.Windows.Controls.Button && window.FindName("ThemeButton") is null, "save as remains available while legacy theme switching is removed");
            Check(window.FindName("UndoButton") is System.Windows.Controls.Button && window.FindName("RedoButton") is System.Windows.Controls.Button && window.FindName("ReportButton") is System.Windows.Controls.Button && window.FindName("HoverCard") is System.Windows.Controls.Border, "history, report and hover controls");
            Check(window.FindName("FloatAutoButton") is System.Windows.Controls.Button && window.FindName("AnalysisStripImage") is System.Windows.Controls.Image && window.FindName("HoverSwatch") is System.Windows.Controls.Border, "automatic float, heat strip and color swatch controls");
            var overlay = new PixelGridOverlay { PixelsWide = 10, PixelsHigh = 10, Zoom = 1, VisibleImage = new System.Windows.Rect(0,0,10,10) };
            overlay.Measure(new System.Windows.Size(10,10)); overlay.Arrange(new System.Windows.Rect(0,0,10,10)); Check(overlay.GridStep() == 4, "low-zoom grid uses labelled major intervals");
            overlay.Zoom = 8; Check(overlay.GridStep() == 1, "zoomed grid uses individual pixels");
            Check(window.FindName("GridToggle") is System.Windows.Controls.CheckBox && window.FindName("GridOverlay") is PixelGridOverlay && ReferenceEquals(System.Windows.Media.VisualTreeHelper.GetParent((System.Windows.DependencyObject)window.FindName("AnalysisStripImage")), window.FindName("PreviewContent")), "view-only grid and heat strip in shared zoom and scroll content");
            Check(window.FindName("InfoButton") is System.Windows.Controls.Button && window.FindName("AnalysisPanel") is System.Windows.Controls.ScrollViewer && window.FindName("FloatPanel") is System.Windows.Controls.ScrollViewer, "design info, analysis and float controls");
            Check(window.FindName("SelvedgePanel") is System.Windows.Controls.ScrollViewer && window.FindName("WeftPanel") is System.Windows.Controls.ScrollViewer && window.FindName("MachinePreviewButton") is System.Windows.Controls.Button, "integrated machine selvedge and box settings");
            var title = (System.Windows.Controls.TextBlock)window.FindName("WindowTitleText");
            var titleHost = (System.Windows.FrameworkElement)System.Windows.Media.VisualTreeHelper.GetParent(title);
            Check(System.Windows.Controls.Grid.GetColumn(titleHost) == 0 && System.Windows.Controls.Grid.GetColumn((System.Windows.FrameworkElement)System.Windows.Media.VisualTreeHelper.GetParent((System.Windows.DependencyObject)window.FindName("CloseWindowButton"))) == 1, "brand title and caption button positions remain balanced");
            var captionButtons = (System.Windows.Controls.StackPanel)System.Windows.Media.VisualTreeHelper.GetParent((System.Windows.DependencyObject)window.FindName("CloseWindowButton"));
            Check(ReferenceEquals(captionButtons.Children[0], window.FindName("MinimizeWindowButton")) && ReferenceEquals(captionButtons.Children[2], window.FindName("CloseWindowButton")), "minimize left and close right in left-to-right caption");
            ThemeManager.Apply(true, false);
            var openStageButton = (System.Windows.Controls.Button)window.FindName("OpenButton");
            Check(((System.Windows.Media.SolidColorBrush)app.Resources["AppBackground"]).Color == (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F4F6FA") && ((System.Windows.Media.SolidColorBrush)openStageButton.Background).Color == System.Windows.Media.Color.FromRgb(0x2C,0x60,0xF6) && ((System.Windows.Media.SolidColorBrush)openStageButton.Foreground).Color == System.Windows.Media.Colors.White, "Vazir reference appearance uses the specified cobalt accent and light surfaces");
            ThemeManager.Apply(false, false);
            var cards = (System.Windows.Controls.ItemsControl)window.FindName("PatternCards");
            Check(cards.ItemsPanel.LoadContent() is System.Windows.Controls.WrapPanel, "pattern gallery wraps rows");
            var gallery = (System.Windows.DependencyObject)window.FindName("PatternGallery");
            bool insideSettings = false;
            for (var parent = System.Windows.Media.VisualTreeHelper.GetParent(gallery); parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
                if (ReferenceEquals(parent, settings)) insideSettings = true;
            Check(insideSettings, "pattern gallery physically in right settings panel");
            Check(window.FindName("PaletteList") is null, "old pattern table removed");
            Check(((System.Windows.Controls.TextBlock)window.FindName("DeveloperText")).Text.Contains("میرخلیلی"), "developer credit in footer");
            Check(System.Windows.Shell.WindowChrome.GetWindowChrome(window) is not null, "resizable custom title bar");
            Check(window.FindName("CloseWindowButton") is System.Windows.Controls.Button && window.FindName("MaximizeWindowButton") is System.Windows.Controls.Button && window.FindName("MinimizeWindowButton") is System.Windows.Controls.Button, "caption buttons");
            Check(window.FindName("PatternCards") is System.Windows.Controls.ItemsControl, "reference-style pattern gallery exists");
            Check(window.FindName("FormatJC6") is System.Windows.Controls.RadioButton, "sample JC6 selector exists");
            var machineExport = (System.Windows.Controls.Button)window.FindName("MachineExportButton");
            Check(!machineExport.IsEnabled, "machine export disabled until a valid input is selected");
            Check(window.FontFamily.GetTypefaces().Any(t => t.TryGetGlyphTypeface(out var glyph) && glyph.FontUri.ToString().Contains("Vazirmatn", StringComparison.OrdinalIgnoreCase)), "embedded font resolves");
            window.Close();
            var about = new AboutWindow(false); Check(about.FontFamily.Source.Contains("Vazirmatn"), "about font"); about.Close();
            Console.WriteLine("Smoke tests passed."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { Directory.Delete(dir, true); }
    }
    private static double DistanceToFittedPath(VectorDesignPath path, System.Windows.Point sample)
    {
        double minimumSquared = double.PositiveInfinity;
        for (int i = 0; i < path.Nodes.Count - 1; i++)
        {
            var from = path.Nodes[i]; var to = path.Nodes[i + 1];
            var p0 = new System.Windows.Point(from.X, from.Y);
            var p1 = from.HasOut ? new System.Windows.Point(from.OutX, from.OutY) : p0;
            var p3 = new System.Windows.Point(to.X, to.Y);
            var p2 = to.HasIn ? new System.Windows.Point(to.InX, to.InY) : p3;
            for (int step = 0; step <= 64; step++)
            {
                double t = step / 64d, u = 1 - t;
                var point = new System.Windows.Point(
                    u * u * u * p0.X + 3 * u * u * t * p1.X + 3 * u * t * t * p2.X + t * t * t * p3.X,
                    u * u * u * p0.Y + 3 * u * u * t * p1.Y + 3 * u * t * t * p2.Y + t * t * t * p3.Y);
                minimumSquared = Math.Min(minimumSquared, (point - sample).LengthSquared);
            }
        }
        return Math.Sqrt(minimumSquared);
    }

    private static void Check(bool condition, string description) { if (!condition) throw new Exception("Failed: " + description); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}

internal sealed class FakeAiAdvisorHandler : System.Net.Http.HttpMessageHandler
{
    public Uri? LastRequestUri { get; private set; }
    public string? LastAuthorization { get; private set; }
    public string? LastBody { get; private set; }
    public System.Net.HttpStatusCode? FailureStatusCode { get; init; }
    public string? FailureBody { get; init; }
    protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken cancellationToken)
    {
        LastRequestUri=request.RequestUri;
        LastAuthorization=request.Headers.Authorization is { } auth ? auth.Scheme+" "+auth.Parameter : null;
        if(FailureStatusCode is { } failureStatus)
            return new System.Net.Http.HttpResponseMessage(failureStatus){Content=new System.Net.Http.StringContent(FailureBody ?? string.Empty,System.Text.Encoding.UTF8,"application/json")};
        if(request.Method==System.Net.Http.HttpMethod.Get && request.RequestUri?.AbsolutePath=="/v1/models")
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new System.Net.Http.StringContent("{\"data\":[{\"id\":\"local/vision-model\"},{\"id\":\"local/text-model\"}]}",System.Text.Encoding.UTF8,"application/json")};
        if(request.Method==System.Net.Http.HttpMethod.Post && request.RequestUri?.AbsolutePath=="/v1/chat/completions")
        {
            LastBody=await request.Content!.ReadAsStringAsync(cancellationToken);
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new System.Net.Http.StringContent("{\"choices\":[{\"message\":{\"content\":\"پیشنهاد: کنتراست رنگ را برای بافت بهتر بازبینی کنید.\"}}]}",System.Text.Encoding.UTF8,"application/json")};
        }
        throw new InvalidOperationException("Unexpected FCC advisor request: "+request.RequestUri);
    }
}
