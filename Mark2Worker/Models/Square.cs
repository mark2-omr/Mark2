namespace Mark2Worker;

public class Square
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int CenterX { get; set; }
    public int CenterY { get; set; }
    // How much it looks like a square of the layout, from 0 to 1
    public double Score { get; set; }
}
