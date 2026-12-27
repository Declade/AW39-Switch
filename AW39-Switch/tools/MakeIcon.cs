using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class MakeIcon
{
    private static void Tile(Graphics g, int color, float x, float y, float w, float h, float radius)
    {
        float d=2*radius;
        using(var path=new GraphicsPath())
        using(var fill=new SolidBrush(Color.FromArgb(255,Color.FromArgb(color)))) {
            path.AddArc(x,y,d,d,180,90);
            path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);
            path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();
            g.FillPath(fill,path);
        }
    }
    private static byte[] Frame(int size)
    {
        using(var image=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(image))
        using(var png=new MemoryStream()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/64f,size/64f);
            Tile(g,0x10151D,0,0,64,64,14);
            Tile(g,0x77E4D1,7,10,23,44,4);
            Tile(g,0xA89BFF,34,10,23,20,4);
            Tile(g,0xFFBC83,34,34,23,20,4);
            image.Save(png,ImageFormat.Png);
            return png.ToArray();
        }
    }
    static void Main(string[] args)
    {
        int[] sizes={16,20,24,32,40,48,64,96,128,256};
        var images=new List<byte[]>();
        using(var file=new BinaryWriter(File.Create(args[0]))) {
            file.Write((ushort)0); file.Write((ushort)1); file.Write((ushort)sizes.Length);
            int offset=6+sizes.Length*16;
            foreach (int size in sizes) {
                var png=Frame(size);
                images.Add(png);
                file.Write((byte)(size%256)); file.Write((byte)(size%256)); file.Write((ushort)0);
                file.Write((ushort)1); file.Write((ushort)32); file.Write(png.Length); file.Write(offset);
                offset+=png.Length;
            }
            foreach (byte[] image in images) file.Write(image);
        }
    }
}
