namespace Mark2Worker;

using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

public class Item : IDisposable
{
    public Image<Rgba32> Image { get; set; }
    // Only created when the log image is requested, so that the full-size copy is not kept otherwise
    public Image<Rgba32>? LogImage { get; set; }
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

    public Item(Page page, double colorThreshold, double areaThreshold, Image<Rgba32> image, bool withLogImage = false)
    {
        Page = page;
        ColorThreshold = colorThreshold;
        AreaThreshold = areaThreshold;
        Image = image;

        LogImage = withLogImage ? image.Clone() : null;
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
        return squares;
    }

    // Finds the largest area of connected dark pixels in the region, which is the square in the corner of the page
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
        var largestCount = 0;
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

                if (count > largestCount)
                {
                    largestCount = count;
                    square = new Square()
                    {
                        X = topLeft[0] + minX,
                        Y = topLeft[1] + minY,
                        Width = maxX - minX,
                        Height = maxY - minY,
                        CenterX = topLeft[0] + (int)(sumX / count),
                        CenterY = topLeft[1] + (int)(sumY / count)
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
        double w = 595.0;
        double h = 842.0;
        double left = w * (0.14 + 0.015);
        double top = h * (0.03 + 0.01);
        double right = w * (0.83 + 0.015);
        double bottom = h * (0.95 + 0.01);

        double u = (xp - left) / (right - left);
        double v = (yp - top) / (bottom - top);

        var xq = Squares[0].CenterX + (Squares[1].CenterX - Squares[0].CenterX) * u + (Squares[3].CenterX - Squares[0].CenterX) * v
            + (Squares[0].CenterX - Squares[1].CenterX + Squares[2].CenterX - Squares[3].CenterX) * u * v;

        var yq = Squares[0].CenterY + (Squares[1].CenterY - Squares[0].CenterY) * u + (Squares[3].CenterY - Squares[0].CenterY) * v
            + (Squares[0].CenterY - Squares[1].CenterY + Squares[2].CenterY - Squares[3].CenterY) * u * v;

        return [(int)xq, (int)yq];
    }

    public void FillRect(int x, int y, int w, int h, Rgba32 c, float a)
    {
        if (LogImage == null)
        {
            return;
        }

        for (int i = x; i < w + x; i++)
        {
            for (int j = y; j < h + y; j++)
            {
                LogImage[i, j] = new Rgba32(
                    ((float)LogImage[i, j].R * (1.0f - a) + (float)c.R * a) / 255.0f,
                    ((float)LogImage[i, j].G * (1.0f - a) + (float)c.G * a) / 255.0f,
                    ((float)LogImage[i, j].B * (1.0f - a) + (float)c.B * a) / 255.0f);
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

    public string ErrorImageBase64()
    {
        LogImage?.Dispose();
        LogImage = Image.Clone();
        FillRect(0, 0, LogImage.Width, LogImage.Height,
            Color.ParseHex("#FF0000FF").ToPixel<Rgba32>(), 0.4f);

        using MemoryStream stream = new();
        LogImage!.SaveAsPng(stream, LogImageEncoder);
        return Convert.ToBase64String(stream.ToArray());
    }

    public string LogImageBase64()
    {
        using MemoryStream stream = new();
        LogImage!.SaveAsPng(stream, LogImageEncoder);
        return Convert.ToBase64String(stream.ToArray());
    }

    public void Dispose()
    {
        Image.Dispose();
        LogImage?.Dispose();
    }
}
