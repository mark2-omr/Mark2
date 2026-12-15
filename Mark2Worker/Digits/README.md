# Handwritten digit recognition

`DigitReader` finds the digit in an answer box and `DigitClassifier` recognizes it with the weights in `mnist-12.bin`.

## Model

`mnist-12.bin` contains the weights of `mnist-12.onnx` from the [ONNX Model Zoo](https://github.com/onnx/models/tree/main/validated/vision/classification/mnist) ([download](https://huggingface.co/onnxmodelzoo/mnist-12)), a convolutional neural network trained with CNTK on the MNIST dataset. The values are unchanged; only the file format differs.

- License: the ONNX Model Zoo is under the Apache License 2.0 (see `LICENSE`), and the README of the model states MIT.
- SHA-256 of `mnist-12.onnx`: `5c688690f8bacf667d4c2074af5ad0646ca328d7ab03eccf944a65b320171bdd`

The file is the following initializers of the model in this order, as little-endian 32-bit floats:

| Initializer | Shape | Use |
| --- | --- | --- |
| `Parameter5` | 8 x 1 x 5 x 5 | Kernels of the first convolution |
| `Parameter6` | 8 | Bias of the first convolution |
| `Parameter87` | 16 x 8 x 5 x 5 | Kernels of the second convolution |
| `Parameter88` | 16 | Bias of the second convolution |
| `Parameter193` | 256 x 10 | Weights of the dense layer |
| `Parameter194` | 10 | Bias of the dense layer |

It was made with:

```python
import onnx
from onnx import numpy_helper

graph = onnx.load("mnist-12.onnx").graph
weights = {i.name: numpy_helper.to_array(i) for i in graph.initializer}
names = ["Parameter5", "Parameter6", "Parameter87", "Parameter88", "Parameter193", "Parameter194"]
with open("mnist-12.bin", "wb") as f:
    f.write(b"".join(weights[name].astype("<f4").tobytes() for name in names))
```
