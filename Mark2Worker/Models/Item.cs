namespace Mark2Worker;

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

public class Item : IDisposable
{
    // The size of the page on the layout, and the size and the centers of the squares in its corners
    private const double PageWidth = 595.0;
    private const double PageHeight = 842.0;
    private const double SquareWidth = PageWidth * 0.03;
    private const double SquareHeight = PageHeight * 0.02;
    private const double Left = PageWidth * 0.14 + SquareWidth / 2;
    private const double Top = PageHeight * 0.03 + SquareHeight / 2;
    private const double Right = PageWidth * 0.83 + SquareWidth / 2;
    private const double Bottom = PageHeight * 0.95 + SquareHeight / 2;

    // The limits are generous, so that only images whose marks would be read at wrong positions are treated
    // as errors. A square as printed has a score of about 0.8 or more, and a scan has a distortion of about 1.
    private const double MinSquareScore = 0.1;
    private const double DistortionTolerance = 0.3;

    // Sharp enough for the size the thumbnails are shown at on a high-density display
    private const int ThumbnailWidth = 320;

    public Image<Rgba32> Image { get; set; }
    public List<Square> Squares { get; set; }
    public Page Page { get; set; }
    public double ColorThreshold { get; set; }
    public double AreaThreshold { get; set; }
    public List<List<int>> Answers { get; set; }

    // Always encode as RGB; otherwise the encoder inherits the source format (e.g. grayscale JPEG) and drops the overlay colors
    private static readonly PngEncoder LogImageEncoder = new()
    {
        ColorType = PngColorType.Rgb,
        BitDepth = PngBitDepth.Bit8
    };
    private static readonly JpegEncoder ThumbnailEncoder = new()
    {
        ColorType = JpegColorType.YCbCrRatio420,
        Quality = 70,
        SkipMetadata = true
    };

    // The areas that were recognized and their colors, drawn over the log image and the thumbnail
    private readonly List<(int X, int Y, int Width, int Height, Rgba32 Color, float Alpha)> overlays = [];

    public Item(Page page, double colorThreshold, double areaThreshold, Image<Rgba32> image)
    {
        Page = page;
        ColorThreshold = colorThreshold;
        AreaThreshold = areaThreshold;
        Image = image;

        Squares = [];
        Answers = [];
    }

    public List<Square> DetectSquares()
    {
        var squares = new List<Square>();
        var margin = new int[] { (int)(Image.Width * 0.01), (int)(Image.Height * 0.01) };
        var size = new int[] { (int)(Image.Width * 0.3), (int)(Image.Height * 0.08) };

        squares.Add(DetectSquare(margin, size));
        squares.Add(DetectSquare([Image.Width - margin[0] - size[0], margin[1]], size));
        squares.Add(DetectSquare([Image.Width - margin[0] - size[0],
            Image.Height - margin[1] - size[1]], size));
        squares.Add(DetectSquare([margin[0], Image.Height - margin[1] - size[1]], size));

        // A photo of the page is distorted as well, so more is allowed the more the areas look like squares
        if (Distortion(squares) > 1 + DistortionTolerance * squares.Min(square => square.Score))
        {
            throw new InvalidOperationException("The squares are not at the corners of the page.");
        }

        return squares;
    }

    // How much the shape formed by the centers of the squares differs from the one on the layout: the ratio
    // between the largest and the smallest scale of the distances between them. It is 1 for the same shape,
    // whatever its size and tilt.
    private static double Distortion(List<Square> squares)
    {
        (double X, double Y)[] layout = [(Left, Top), (Right, Top), (Right, Bottom), (Left, Bottom)];

        List<double> scales = [];
        for (var i = 0; i < squares.Count; i++)
        {
            for (var j = i + 1; j < squares.Count; j++)
            {
                scales.Add(double.Hypot(squares[i].CenterX - squares[j].CenterX, squares[i].CenterY - squares[j].CenterY)
                    / double.Hypot(layout[i].X - layout[j].X, layout[i].Y - layout[j].Y));
            }
        }
        return scales.Max() / scales.Min();
    }

    // How much an area of connected dark pixels looks like a square of the layout, from 0 to 1: it has the
    // expected width and height, and is filled. Black edges of the scan and dust have scores close to 0.
    private double SquareScore(int width, int height, int count)
    {
        var widthRatio = width / (Image.Width * SquareWidth / PageWidth);
        var heightRatio = height / (Image.Height * SquareHeight / PageHeight);
        return Math.Min(widthRatio, 1 / widthRatio) * Math.Min(heightRatio, 1 / heightRatio) * count / ((double)width * height);
    }

    // Finds the square in the corner of the page: the area of connected dark pixels in the region that looks most like it
    Square DetectSquare(int[] topLeft, int[] size)
    {
        var isDark = new bool[size[0], size[1]];
        for (var i = 0; i < size[0]; i++)
        {
            for (var j = 0; j < size[1]; j++)
            {
                isDark[i, j] = Image[i + topLeft[0], j + topLeft[1]].R < 128;
            }
        }

        Square? square = null;
        var bestScore = MinSquareScore;
        var stack = new Stack<(int X, int Y)>();
        for (var i = 0; i < size[0]; i++)
        {
            for (var j = 0; j < size[1]; j++)
            {
                if (!isDark[i, j])
                {
                    continue;
                }

                // Follow the dark pixels connected to this one in 8 directions.
                // They are cleared when found, so that each pixel belongs to one area and is visited once.
                var count = 0;
                long sumX = 0;
                long sumY = 0;
                var (minX, maxX, minY, maxY) = (i, i, j, j);
                isDark[i, j] = false;
                stack.Push((i, j));
                while (stack.TryPop(out var pixel))
                {
                    count++;
                    sumX += pixel.X;
                    sumY += pixel.Y;
                    minX = Math.Min(minX, pixel.X);
                    maxX = Math.Max(maxX, pixel.X);
                    minY = Math.Min(minY, pixel.Y);
                    maxY = Math.Max(maxY, pixel.Y);

                    for (var x = Math.Max(pixel.X - 1, 0); x <= Math.Min(pixel.X + 1, size[0] - 1); x++)
                    {
                        for (var y = Math.Max(pixel.Y - 1, 0); y <= Math.Min(pixel.Y + 1, size[1] - 1); y++)
                        {
                            if (isDark[x, y])
                            {
                                isDark[x, y] = false;
                                stack.Push((x, y));
                            }
                        }
                    }
                }

                var score = SquareScore(maxX - minX + 1, maxY - minY + 1, count);
                if (score > bestScore)
                {
                    bestScore = score;
                    square = new Square()
                    {
                        X = topLeft[0] + minX,
                        Y = topLeft[1] + minY,
                        Width = maxX - minX,
                        Height = maxY - minY,
                        CenterX = topLeft[0] + (int)(sumX / count),
                        CenterY = topLeft[1] + (int)(sumY / count),
                        Score = score
                    };
                }
            }
        }

        if (square == null)
        {
            throw new InvalidOperationException("No square was found in the corner of the page.");
        }

        FillRect(square.X, square.Y, square.Width, square.Height, Color.ParseHex("#FF0000FF").ToPixel<Rgba32>(), 0.8f);

        return square;
    }

    // Converts a position on the layout to a position on the image, from the centers of the four squares.
    // The centers form a rectangle on the layout, so the position between them (u, v) is calculated for each axis.
    public int[] BilinearInterpolation(int xp, int yp)
    {
        double u = (xp - Left) / (Right - Left);
        double v = (yp - Top) / (Bottom - Top);

        var xq = Squares[0].CenterX + (Squares[1].CenterX - Squares[0].CenterX) * u + (Squares[3].CenterX - Squares[0].CenterX) * v
            + (Squares[0].CenterX - Squares[1].CenterX + Squares[2].CenterX - Squares[3].CenterX) * u * v;

        var yq = Squares[0].CenterY + (Squares[1].CenterY - Squares[0].CenterY) * u + (Squares[3].CenterY - Squares[0].CenterY) * v
            + (Squares[0].CenterY - Squares[1].CenterY + Squares[2].CenterY - Squares[3].CenterY) * u * v;

        return [(int)xq, (int)yq];
    }

    private void FillRect(int x, int y, int w, int h, Rgba32 c, float a)
    {
        overlays.Add((x, y, w, h, c, a));
    }

    // Draws the overlays on the image or on a smaller version of it
    private void DrawOverlays(Image<Rgba32> image)
    {
        var scaleX = (double)image.Width / Image.Width;
        var scaleY = (double)image.Height / Image.Height;
        foreach (var (x, y, w, h, c, a) in overlays)
        {
            var (left, right) = ((int)Math.Round(x * scaleX), (int)Math.Round((x + w) * scaleX));
            var (top, bottom) = ((int)Math.Round(y * scaleY), (int)Math.Round((y + h) * scaleY));
            for (int i = Math.Max(left, 0); i < Math.Min(right, image.Width); i++)
            {
                for (int j = Math.Max(top, 0); j < Math.Min(bottom, image.Height); j++)
                {
                    image[i, j] = new Rgba32(
                        ((float)image[i, j].R * (1.0f - a) + (float)c.R * a) / 255.0f,
                        ((float)image[i, j].G * (1.0f - a) + (float)c.G * a) / 255.0f,
                        ((float)image[i, j].B * (1.0f - a) + (float)c.B * a) / 255.0f);
                }
            }
        }
    }

    public void Recognize()
    {
        Squares = DetectSquares();
        Answers = [];

        foreach (var (question, qid) in Page.Questions.Select((question, qid) => (question, qid)))
        {
            List<int> _answers = [];
            if (question.Type == 1)
            {
                foreach (var area in question.Areas)
                {
                    var topLeft = BilinearInterpolation(area.X, area.Y);
                    var bottomRight = BilinearInterpolation(area.X + area.Width, area.Y + area.Height);

                    int count = 0;
                    for (int i = topLeft[0]; i < bottomRight[0]; i++)
                    {
                        for (int j = topLeft[1]; j < bottomRight[1]; j++)
                        {
                            if (Image[i, j].R < (int)((1 - ColorThreshold) * 255))
                            {
                                count++;
                            }
                        }
                    }
                    if ((double)count / ((bottomRight[0] - topLeft[0]) * (bottomRight[1] - topLeft[1])) > AreaThreshold)
                    {
                        _answers.Add(area.Value);
                        FillRect(topLeft[0], topLeft[1], bottomRight[0] - topLeft[0], bottomRight[1] - topLeft[1],
                            Color.ParseHex("#00FF00FF").ToPixel<Rgba32>(), 0.4f);
                    }
                    else
                    {
                        FillRect(topLeft[0], topLeft[1], bottomRight[0] - topLeft[0], bottomRight[1] - topLeft[1],
                            Color.ParseHex("#FF0000FF").ToPixel<Rgba32>(), 0.4f);
                    }
                }
            }
            else if (question.Type == 2)
            {
                var area = question.Areas[0];
                var topLeft = BilinearInterpolation(area.X, area.Y);
                var bottomRight = BilinearInterpolation(area.X + area.Width, area.Y + area.Height);

                // Blank boxes have no answer and uncertain digits have two, like marks in mark questions
                _answers = DigitReader.Read(Brightness(topLeft, bottomRight),
                    bottomRight[0] - topLeft[0], bottomRight[1] - topLeft[1], ColorThreshold);

                var color = _answers.Count switch
                {
                    0 => "#FF0000FF",
                    1 => "#0000FFFF",
                    _ => "#FFA500FF"
                };
                FillRect(topLeft[0], topLeft[1], bottomRight[0] - topLeft[0], bottomRight[1] - topLeft[1],
                    Color.ParseHex(color).ToPixel<Rgba32>(), 0.4f);
            }
            else if (question.Type == 3)
            {
            }

            Answers.Add(_answers);
        }
    }

    // The red channel of an area row by row, the same as what marks are recognized from
    private byte[] Brightness(int[] topLeft, int[] bottomRight)
    {
        int width = bottomRight[0] - topLeft[0];
        var pixels = new byte[width * (bottomRight[1] - topLeft[1])];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = Image[topLeft[0] + i % width, topLeft[1] + i / width].R;
        }
        return pixels;
    }

    public List<List<int>> ErrorAnswers()
    {
        var Answers = new List<List<int>>();
        foreach (var (question, qid) in Page.Questions.Select((question, qid) => (question, qid)))
        {
            Answers.Add([-999, -999]);
        }
        return Answers;
    }

    // Covers the whole image in red instead of the areas found before the error
    public void MarkAsError()
    {
        overlays.Clear();
        FillRect(0, 0, Image.Width, Image.Height, Color.ParseHex("#FF0000FF").ToPixel<Rgba32>(), 0.4f);
    }

    // Draws on the image itself, so that no full-size copy is needed. Call it after the recognition.
    public string LogImageBase64()
    {
        DrawOverlays(Image);
        using MemoryStream stream = new();
        Image.SaveAsPng(stream, LogImageEncoder);
        return Convert.ToBase64String(stream.ToArray());
    }

    public byte[] ThumbnailJpeg()
    {
        using var thumbnail = Shrink(ThumbnailWidth);
        DrawOverlays(thumbnail);

        using MemoryStream stream = new();
        thumbnail.SaveAsJpeg(stream, ThumbnailEncoder);
        return stream.ToArray();
    }

    // Averages the pixels that fall on each pixel of the smaller image. This is done for every image that is
    // recognized, and Resize of ImageSharp would take about half as long as the recognition itself.
    private Image<Rgba32> Shrink(int maxWidth)
    {
        var width = Math.Min(maxWidth, Image.Width);
        var height = Math.Clamp((int)Math.Round((double)Image.Height * width / Image.Width), 1, Image.Height);
        Image<Rgba32> shrunk = new(width, height);

        // The first column of the image for each column of the smaller one, and the end of the last one
        var columns = Enumerable.Range(0, width + 1).Select(x => (int)((long)x * Image.Width / width)).ToArray();
        var sums = new int[width * 3];
        Image.ProcessPixelRows(shrunk, (source, target) =>
        {
            for (var y = 0; y < height; y++)
            {
                var top = (int)((long)y * source.Height / height);
                var bottom = (int)((long)(y + 1) * source.Height / height);
                Array.Clear(sums);
                for (var sourceY = top; sourceY < bottom; sourceY++)
                {
                    var row = source.GetRowSpan(sourceY);
                    for (var x = 0; x < width; x++)
                    {
                        var (r, g, b) = (0, 0, 0);
                        foreach (var pixel in row[columns[x]..columns[x + 1]])
                        {
                            r += pixel.R;
                            g += pixel.G;
                            b += pixel.B;
                        }
                        sums[x * 3] += r;
                        sums[x * 3 + 1] += g;
                        sums[x * 3 + 2] += b;
                    }
                }

                var targetRow = target.GetRowSpan(y);
                for (var x = 0; x < width; x++)
                {
                    var count = (columns[x + 1] - columns[x]) * (bottom - top);
                    targetRow[x] = new Rgba32((byte)(sums[x * 3] / count), (byte)(sums[x * 3 + 1] / count), (byte)(sums[x * 3 + 2] / count));
                }
            }
        });
        return shrunk;
    }

    public void Dispose()
    {
        Image.Dispose();
    }
}
