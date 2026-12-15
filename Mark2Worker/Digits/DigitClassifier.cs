namespace Mark2Worker;

// Runs the mnist-12 model of the ONNX Model Zoo (see README.md in this folder), a small convolutional
// neural network. It has only about 6,000 parameters, so it is computed here instead of with ONNX Runtime.
public static class DigitClassifier
{
    // The width and height of the input image
    public const int Size = 28;

    private const int KernelSize = 5;
    private const int Channels1 = 8;
    private const int Channels2 = 16;
    private const int PooledSize = 4;
    private const int Digits = 10;

    private static readonly float[] Kernels1;
    private static readonly float[] Bias1;
    private static readonly float[] Kernels2;
    private static readonly float[] Bias2;
    private static readonly float[] DenseWeights;
    private static readonly float[] DenseBias;

    static DigitClassifier()
    {
        using var stream = typeof(DigitClassifier).Assembly.GetManifestResourceStream("mnist-12.bin")!;
        using BinaryReader reader = new(stream);

        Kernels1 = ReadFloats(Channels1 * KernelSize * KernelSize);
        Bias1 = ReadFloats(Channels1);
        Kernels2 = ReadFloats(Channels2 * Channels1 * KernelSize * KernelSize);
        Bias2 = ReadFloats(Channels2);
        DenseWeights = ReadFloats(Channels2 * PooledSize * PooledSize * Digits);
        DenseBias = ReadFloats(Digits);

        float[] ReadFloats(int count)
        {
            var values = new float[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = reader.ReadSingle();
            }
            return values;
        }
    }

    // Returns the probability of each digit. The image is 28 x 28, row by row, from 0 (paper) to 1 (ink).
    public static float[] Classify(float[] image)
    {
        var scores = Scores(image);
        var max = scores.Max();
        var exps = scores.Select(s => MathF.Exp(s - max)).ToArray();
        var sum = exps.Sum();
        return exps.Select(e => e / sum).ToArray();
    }

    // The output of the model before softmax
    public static float[] Scores(float[] image)
    {
        var layer1 = MaxPool(Convolve(image, 1, Size, Kernels1, Bias1), Channels1, Size, 2);
        var layer2 = MaxPool(Convolve(layer1, Channels1, Size / 2, Kernels2, Bias2), Channels2, Size / 2, 3);

        var scores = (float[])DenseBias.Clone();
        for (int i = 0; i < layer2.Length; i++)
        {
            for (int d = 0; d < Digits; d++)
            {
                scores[d] += layer2[i] * DenseWeights[i * Digits + d];
            }
        }
        return scores;
    }

    // Convolution that keeps the size (zero padding), followed by ReLU
    private static float[] Convolve(float[] input, int inputChannels, int size, float[] kernels, float[] bias)
    {
        const int padding = KernelSize / 2;
        int area = size * size;
        var output = new float[bias.Length * area];

        for (int o = 0; o < bias.Length; o++)
        {
            var plane = output.AsSpan(o * area, area);
            plane.Fill(bias[o]);

            for (int c = 0; c < inputChannels; c++)
            {
                for (int k = 0; k < KernelSize * KernelSize; k++)
                {
                    float weight = kernels[(o * inputChannels + c) * KernelSize * KernelSize + k];
                    int dx = k % KernelSize - padding;
                    int dy = k / KernelSize - padding;

                    for (int y = Math.Max(0, -dy); y < Math.Min(size, size - dy); y++)
                    {
                        int source = c * area + (y + dy) * size + dx;
                        for (int x = Math.Max(0, -dx); x < Math.Min(size, size - dx); x++)
                        {
                            plane[y * size + x] += weight * input[source + x];
                        }
                    }
                }
            }

            for (int i = 0; i < area; i++)
            {
                plane[i] = MathF.Max(plane[i], 0);
            }
        }
        return output;
    }

    private static float[] MaxPool(float[] input, int channels, int size, int pool)
    {
        int pooledSize = size / pool;
        var output = new float[channels * pooledSize * pooledSize];

        for (int c = 0; c < channels; c++)
        {
            for (int y = 0; y < pooledSize * pool; y++)
            {
                for (int x = 0; x < pooledSize * pool; x++)
                {
                    ref float value = ref output[(c * pooledSize + y / pool) * pooledSize + x / pool];
                    value = MathF.Max(value, input[(c * size + y) * size + x]);
                }
            }
        }
        return output;
    }
}
