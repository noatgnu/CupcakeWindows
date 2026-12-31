using ZXing.QrCode.Internal;

namespace Cupcake.Core.Editing;

public static class QrCode
{
    public static bool[,] Create(string text)
    {
        var matrix = Encoder.encode(text, ErrorCorrectionLevel.M).Matrix;
        var modules = new bool[matrix.Height, matrix.Width];
        for (var row = 0; row < matrix.Height; row++)
        {
            for (var column = 0; column < matrix.Width; column++)
            {
                modules[row, column] = matrix[column, row] == 1;
            }
        }

        return modules;
    }
}
