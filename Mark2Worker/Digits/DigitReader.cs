namespace Mark2Worker;

// Reads the handwritten digit in an answer box
public static class DigitReader
{
    // A digit read with a lower probability needs to be checked by the user
    private const float MinProbability = 0.9f;

    // The model was trained on digits that fit in 20 x 20 pixels
    private const int DigitSize = 20;

    // Returns no values for a blank box, the digit, or the two most probable digits when it is uncertain.
    // The pixels are the brightness of the box, row by row.
    public static List<int> Read(byte[] pixels, int width, int height, double colorThreshold)
    {
        var image = Normalize(pixels, width, height, colorThreshold);
        if (image == null)
        {
            return [];
        }

        var probabilities = DigitClassifier.Classify(image);
        var digits = Enumerable.Range(0, probabilities.Length).OrderByDescending(d => probabilities[d]).ToList();
        return probabilities[digits[0]] >= MinProbability ? [digits[0]] : [digits[0], digits[1]];
    }

    // Converts the box to the input of the model, or returns null when nothing is written in it
    public static float[]? Normalize(byte[] pixels, int width, int height, double colorThreshold)
    {
        if (width < 8 || height < 8)
        {
            return null;
        }

        // Most of the box is paper, so the median is its brightness even on tinted or dark scans
        int paper = Median(pixels);
        double inkLevel = paper - colorThreshold * 255;
        var ink = Array.ConvertAll(pixels, p => p < inkLevel);

        var box = InsideOfFrame(ink, width, height);
        if (!KeepDigit(ink, width, box))
        {
            return null;
        }

        int darkest = pixels.Where((_, i) => ink[i]).Min();
        var darkness = new float[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            darkness[i] = ink[i] ? (float)(paper - pixels[i]) / (paper - darkest) : 0;
        }

        return FitToModel(darkness, width, height);
    }

    private static int Median(byte[] pixels)
    {
        var histogram = new int[256];
        foreach (var pixel in pixels)
        {
            histogram[pixel]++;
        }

        int value = 0;
        for (int count = histogram[0]; count <= pixels.Length / 2; count += histogram[value])
        {
            value++;
        }
        return value;
    }

    // Finds the printed frame of the box near the edges and returns the area inside it
    private static Bounds InsideOfFrame(bool[] ink, int width, int height)
    {
        // A slightly rotated line does not stay in a row, so look at as many rows at once
        int band = Math.Max(2, (int)Math.Round(Math.Min(width, height) * 0.04));

        bool At(int x, int y) => ink[y * width + x];
        var top = FindLine(width, height, At);
        var bottom = FindLine(width, height, (x, y) => At(x, height - 1 - y));
        var left = FindLine(height, width, (y, x) => At(x, y));
        var right = FindLine(height, width, (y, x) => At(width - 1 - x, y));

        // When the area is not exactly on the frame, a line ends inside the area, at the corner with
        // the next line. Other lines that end there are strokes, such as the top of a 7.
        bool IsFrame(Line line, Line start, Line end) =>
            line.Depth > 0 && (line.StartGap == 0 || start.Depth > 0) && (line.EndGap == 0 || end.Depth > 0);

        return new Bounds(
            IsFrame(left, top, bottom) ? left.Depth : 0,
            IsFrame(top, left, right) ? top.Depth : 0,
            width - (IsFrame(right, top, bottom) ? right.Depth : 0),
            height - (IsFrame(bottom, left, right) ? bottom.Depth : 0));

        // Finds the line closest to an edge. Seen from that edge, x runs along it and y away from it.
        Line FindLine(int length, int depth, Func<int, int, bool> hasInk)
        {
            int tolerance = length / 20;
            Line line = new(0, length, length);
            for (int y = 0; y < depth * 0.15; y++)
            {
                var covered = Enumerable.Range(0, length)
                    .Where(x => Enumerable.Range(y, band).Any(d => hasInk(x, d))).ToList();

                // Digits hardly ever reach from one edge to the other
                int startGap = covered.Count > 0 ? covered[0] : length;
                int endGap = covered.Count > 0 ? length - 1 - covered[^1] : length;
                if (startGap + endGap < length * 0.3 && covered.Count >= (length - startGap - endGap) * 0.9)
                {
                    // The first and the last rows of a rotated line have only a part of it
                    line = new Line(y + band,
                        Math.Min(line.StartGap, startGap > tolerance ? startGap : 0),
                        Math.Min(line.EndGap, endGap > tolerance ? endGap : 0));
                }
                else if (line.Depth > 0)
                {
                    break;
                }
            }
            return line;
        }
    }

    // Erases everything but the digit: the frame, its remains, and specks of dust.
    // Returns false when nothing is left.
    private static bool KeepDigit(bool[] ink, int width, Bounds box)
    {
        int boxSize = Math.Min(box.Width, box.Height);
        int marginX = (int)(box.Width * 0.12);
        int marginY = (int)(box.Height * 0.12);

        var pixels = (bool[])ink.Clone();
        Array.Clear(ink);

        int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
        for (int y = box.Top; y < box.Bottom; y++)
        {
            for (int x = box.Left; x < box.Right; x++)
            {
                if (!pixels[y * width + x])
                {
                    continue;
                }

                var part = TakeConnected(pixels, width, box, x, y, out var bounds);
                bool isSpeck = Math.Max(bounds.Width, bounds.Height) < boxSize * 0.1;
                bool isFrame = (bounds.Left == box.Left && bounds.Right <= box.Left + marginX)
                    || (bounds.Right == box.Right && bounds.Left >= box.Right - marginX)
                    || (bounds.Top == box.Top && bounds.Bottom <= box.Top + marginY)
                    || (bounds.Bottom == box.Bottom && bounds.Top >= box.Bottom - marginY);
                if (isSpeck || isFrame)
                {
                    continue;
                }

                part.ForEach(i => ink[i] = true);
                left = Math.Min(left, bounds.Left);
                top = Math.Min(top, bounds.Top);
                right = Math.Max(right, bounds.Right);
                bottom = Math.Max(bottom, bounds.Bottom);
            }
        }

        return Math.Max(right - left, bottom - top) >= boxSize * 0.2;
    }

    // Takes the pixels connected to the given one out of the image
    private static List<int> TakeConnected(bool[] pixels, int width, Bounds box, int startX, int startY, out Bounds bounds)
    {
        int left = startX, top = startY, right = startX, bottom = startY;
        List<int> part = [startY * width + startX];
        pixels[part[0]] = false;

        for (int n = 0; n < part.Count; n++)
        {
            int px = part[n] % width;
            int py = part[n] / width;
            left = Math.Min(left, px);
            top = Math.Min(top, py);
            right = Math.Max(right, px);
            bottom = Math.Max(bottom, py);

            for (int y = Math.Max(box.Top, py - 1); y < Math.Min(box.Bottom, py + 2); y++)
            {
                for (int x = Math.Max(box.Left, px - 1); x < Math.Min(box.Right, px + 2); x++)
                {
                    if (pixels[y * width + x])
                    {
                        pixels[y * width + x] = false;
                        part.Add(y * width + x);
                    }
                }
            }
        }

        bounds = new Bounds(left, top, right + 1, bottom + 1);
        return part;
    }

    // Scales the digit to the size the model was trained on, with its center of mass at the center
    private static float[] FitToModel(float[] darkness, int width, int height)
    {
        var bounds = BoundsOf(darkness, width);
        double scale = (double)DigitSize / Math.Max(bounds.Width, bounds.Height);
        int scaledWidth = Math.Max(1, (int)Math.Round(bounds.Width * scale));
        int scaledHeight = Math.Max(1, (int)Math.Round(bounds.Height * scale));

        var scaled = new float[scaledWidth * scaledHeight];
        double sum = 0, sumX = 0, sumY = 0;
        for (int y = 0; y < scaledHeight; y++)
        {
            for (int x = 0; x < scaledWidth; x++)
            {
                float value = Average(
                    bounds.Left + (double)bounds.Width * x / scaledWidth, bounds.Left + (double)bounds.Width * (x + 1) / scaledWidth,
                    bounds.Top + (double)bounds.Height * y / scaledHeight, bounds.Top + (double)bounds.Height * (y + 1) / scaledHeight);
                scaled[y * scaledWidth + x] = value;
                sum += value;
                sumX += value * x;
                sumY += value * y;
            }
        }

        const int size = DigitClassifier.Size;
        int offsetX = (int)Math.Round(size / 2 - sumX / sum);
        int offsetY = (int)Math.Round(size / 2 - sumY / sum);
        float max = scaled.Max();

        var image = new float[size * size];
        for (int i = 0; i < scaled.Length; i++)
        {
            int x = i % scaledWidth + offsetX;
            int y = i / scaledWidth + offsetY;
            if (x >= 0 && y >= 0 && x < size && y < size)
            {
                image[y * size + x] = scaled[i] / max;
            }
        }
        return image;

        // The average over an area with fractional edges
        float Average(double left, double right, double top, double bottom)
        {
            double total = 0;
            for (int y = (int)top; y < Math.Min(height, (int)Math.Ceiling(bottom)); y++)
            {
                for (int x = (int)left; x < Math.Min(width, (int)Math.Ceiling(right)); x++)
                {
                    total += darkness[y * width + x]
                        * (Math.Min(x + 1, right) - Math.Max(x, left)) * (Math.Min(y + 1, bottom) - Math.Max(y, top));
                }
            }
            return (float)(total / ((right - left) * (bottom - top)));
        }
    }

    private static Bounds BoundsOf(float[] darkness, int width)
    {
        int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
        for (int i = 0; i < darkness.Length; i++)
        {
            if (darkness[i] > 0)
            {
                left = Math.Min(left, i % width);
                top = Math.Min(top, i / width);
                right = Math.Max(right, i % width + 1);
                bottom = Math.Max(bottom, i / width + 1);
            }
        }
        return new Bounds(left, top, right, bottom);
    }

    // A line along an edge: how far it reaches into the box, and the gaps between its ends and the corners
    private readonly record struct Line(int Depth, int StartGap, int EndGap);

    // Right and Bottom are exclusive
    private readonly record struct Bounds(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }
}
