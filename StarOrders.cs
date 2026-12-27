using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace Cookbook;

readonly record struct OrderSlot(Rectangle Title, Point Button)
{
    private static bool Paper(Color c) => c.R > 209 && c.G > 205 && c.B > 165 &&
        c.R - c.B is >= 10 and <= 54 && Math.Abs(c.R - c.G) <= 15;
    private static bool Mint(Color c) => c.G > 145 && c.G - c.R > 14 && c.B >= c.R && c.B > 140;
    public static List<OrderSlot> Locate(Bitmap frame, Size viewport)
    {
        var slots = new List<OrderSlot>();
        int mint = 0;
        for (int x = 85; x < 640; x += 23)
            if (Mint(frame.GetPixel(x, 15)) || Mint(frame.GetPixel(x, 32)) || Mint(frame.GetPixel(x, 42))) mint++;
        if (mint < 7 || viewport.Height <= 0 || viewport.Width/(double)viewport.Height is < 1.0 or > 4.0) return slots;

        // Find the cream paper independently on each scrolled row. Measure in
        // card widths, correcting the nonuniform scale of the 720x405 preview.
        var seen = new List<Rectangle>();
        double aspect = viewport.Width * 405.0 / (viewport.Height * 720);
        for (int y = 50; y < 367; y += 3)
        {
            int start = 0, end = -10;
            for (int x = 0; x <= 720; x++)
            {
                if (x < 720 && Paper(frame.GetPixel(x,y)))
                {
                    if (end < 0) start = x;
                    end = x;
                    continue;
                }
                if (end < 0 || x - end <= 3 && x < 720) continue;
                int w = end - start + 1;
                end = -10;
                if (w < 88 || w > 175 || seen.Any(r => r.Contains(start+w/2,y))) continue;

                // Ignore short stripes that end inside the paper.
                if (start < 3 || start+w > 717 || !MintOrBorder(start-3) || !MintOrBorder(start+w+2)) continue;
                bool MintOrBorder(int px)
                {
                    var c = frame.GetPixel(px,y);
                    return c.G > c.R + 7 || c.B > c.R + 5 || c.R > c.G + 14 && c.R > 140 && c.B > 112;
                }
                int h = (int)Math.Round(w*aspect);
                bool Row(int row)
                {
                    int n=0;
                    for (int i=1;i<20;i++)
                        if (Paper(frame.GetPixel(start+i*w/20,row))) n++;
                    return n >= 6;
                }
                int a=y, b=y;
                for(int k=y-1;k>42 && a-k<=6;k--) if(Row(k)) a=k;
                for(int k=y+1;k<376 && k-b<=6;k++) if(Row(k)) b=k;
                if (b-a < h*.48 || b-a > h*1.10) continue;
                if(b<354 && b-a < h*.86 && a>=61) continue;
                if (a < 61 && b-a < h*.85) a=b-(int)(h*.91);
                if (a+h*.26 < 52 || a+h*.51 > Math.Min(370,b+3)) continue;

                seen.Add(new Rectangle(start,a,w,b-a+1));
                var rect = new Rectangle(start+(int)(.47*w), a+(int)(.268*h),
                    (int)(.50*w), (int)Math.Round(.112*h));
                int ink=0, first=rect.Right, last=0;
                for (int u=rect.Left;u<rect.Right;u++)
                for (int v=rect.Top;v<rect.Bottom;v++)
                {
                    var c=frame.GetPixel(u,v);
                    if (c.R>=155 || c.G>=140 || c.B>=119) continue;
                    ink++;
                    first=Math.Min(first,u);
                    last=Math.Max(last,u);
                }
                if (ink < 10 || last-first < .095*w || first>start+.65*w) continue;
                slots.Add(new OrderSlot(rect,new Point(start+(int)(w*.86),a+(int)(h*.435))));
            }
        }
        return slots.OrderBy(s=>s.Title.Y/5).ThenBy(s=>s.Title.X).Take(12).ToList();
    }

    public byte[] Crop(Bitmap screen, Rectangle viewport, int variant)
    {
        var r = new RectangleF(viewport.X+Title.X*viewport.Width/720f,viewport.Y+Title.Y*viewport.Height/405f,
            Title.Width*viewport.Width/720f,Title.Height*viewport.Height/405f);
        using var bitmap = new Bitmap(340,112);
        using(var g=Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(screen,new Rectangle(20,20,300,68),r,GraphicsUnit.Pixel);
        }
        if(variant!=1)
        for(int x=20;x<320;x++)
        for(int y=20;y<92;y++)
        {
            var c=bitmap.GetPixel(x,y);
            int value=Math.Clamp((c.G-(variant==0 ? 95 : 137))*3,0,255);
            bitmap.SetPixel(x,y,Color.FromArgb(value,value,value));
        }
        using var ms=new MemoryStream();
        bitmap.Save(ms,ImageFormat.Png);
        return ms.ToArray();
    }
}
// Each visible card owns its own non-activating overlay. Only keep a result
// while its title pixels and coordinates still belong to the same card.
sealed class OrderHints
{
    private sealed class Hint
    {
        public required OrderSlot Slot;
        public required byte[] Ink;
        public required RecipeOverlay Window;
        public int Frames;
        public int Attempts;
        public DateTime Next;
        public Recipe? Dish;
    }
    private readonly List<Hint> hints = new();
    private readonly Stack<RecipeOverlay> pool = new();
    private Recipe[]? catalog;
    private Rectangle lastBounds;
    public bool Owns(nint handle) => handle!=0 && hints.Any(h=>h.Window.Handle==handle);
    private void Release(Hint h)
    {
        if (h.Window.IsVisible) h.Window.Log?.Record($"Order overlay removed at {h.Slot.Button}");
        h.Window.Clear();
        hints.Remove(h);
        pool.Push(h.Window);
    }
    public void Clear()
    {
        foreach (var h in hints.ToArray()) Release(h);
    }

    private static byte[] Pixels(Bitmap frame, Rectangle rect)
    {
        byte[] pixels = new byte[rect.Width*rect.Height];
        int n=0;
        for(int y=rect.Top;y<rect.Bottom;y++)
        for(int x=rect.Left;x<rect.Right;x++) pixels[n++]=frame.GetPixel(x,y).G;
        return pixels;
    }
    private static bool Same(byte[] a, byte[] b)
    {
        int different=0;
        for(int i=0;i<a.Length;i++) if(Math.Abs(a[i]-b[i])>32 && ++different>Math.Max(3,a.Length/100)) return false;
        return true;
    }

    public void Observe(List<OrderSlot> slots, Bitmap frame, Rectangle bounds, RecipeBook book, CookingDiagnostics log)
    {
        if (catalog!=book.Entries || bounds!=lastBounds) Clear();
        lastBounds=bounds;
        catalog=book.Entries;
        foreach(var h in hints.ToArray())
        {
            if ((!slots.Contains(h.Slot) && !h.Window.Expanded) ||
                !Same(h.Ink,Pixels(frame,h.Slot.Title))) Release(h);
        }
        foreach(var slot in slots)
        {
            var hint=hints.FirstOrDefault(h=>h.Slot==slot);
            if(hint==null)
            {
                if(hints.Any(h=>h.Slot.Title.IntersectsWith(slot.Title))) continue;
                var window=pool.TryPop(out var old) ? old : new RecipeOverlay { Log=log };
                hint=new Hint{Slot=slot,Ink=Pixels(frame,slot.Title),Window=window};
                hints.Add(hint);
            }
            hint.Frames++;
            if(hint.Dish!=null) hint.Window.DisplayOrder(bounds,slot);
        }
    }
    public bool Active => hints.Count>0;
    public int Visible => hints.Count(h=>h.Window.IsVisible);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true)]
    private static extern int LCMapStringEx(string locale,uint flags,string input,int length,
        [System.Runtime.InteropServices.Out] char[] output,int capacity,nint version,nint reserved,nint sort);

    private static string Simplify(string raw)
    {
        var buffer=new char[raw.Length*2];
        int count=LCMapStringEx("zh-CN",0x02000000,raw,raw.Length,buffer,buffer.Length,0,0,0);
        return count>0 ? new string(buffer,0,count) : raw;
    }

    public async System.Threading.Tasks.Task Read(Bitmap screen, Rectangle viewport, RecipeBook book,
        TitleReader reader, CookingDiagnostics log)
    {
        foreach(var h in hints.Where(h=>h.Frames>=2 && h.Dish==null && h.Attempts<3 && h.Next<=DateTime.UtcNow).ToArray())
        {
            if(!hints.Contains(h)) return;
            h.Attempts++;
            h.Next=DateTime.UtcNow.AddSeconds(4);
            Recipe? selected=null;
            var votes = new List<Recipe>();
            bool approximate=false;
            for(int variant=0;variant<3;variant++)
            {
                string raw=await reader.ReadAsync(h.Slot.Crop(screen,viewport,variant));
                if(!hints.Contains(h) || book.Entries!=catalog) return;
                if(raw.Length<2 || raw.Any(c=>c<'\u3400'||c>'\u9fff')) continue;
                string name=Simplify(raw);
                var match=book.Match(name);
                if(match.IsExact) { selected=match.Selected; break; }
                if(name.Length>=3 && match.Selected!=null) votes.Add(match.Selected);
            }
            if(selected==null && votes.Distinct().Count()==1)
            {
                selected=votes[0];
                approximate=true;
            }
            log.Record($"Order title={h.Slot.Title} attempt={h.Attempts} recipeIndex={Array.IndexOf(book.Entries,selected)} approximate={approximate}");
            if(selected==null) { log.Count("OrderMisses"); continue; }
            h.Dish=selected;
            h.Window.UpdateRecipe(selected.Name,(approximate ? "近似匹配，请核对菜名\n" : "")+selected.Describe());
            log.Count("OrderMatches");
        }
    }
}
