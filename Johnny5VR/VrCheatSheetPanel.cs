using System.Numerics;
using System.Runtime.InteropServices;
using Valve.VR;
namespace Johnny5VR;

// Follow controller cheat sheet: a floating window opened from the Follow menus.
// Hold Trigger on its title bar to move it; × closes it. While your controller points at it,
// it takes the trigger, so pointing at the sheet never switches Movement / Hand mode.
internal sealed class VrCheatSheetPanel:IDisposable
{
    internal const int Width=1400,Height=930;
    internal const float WidthMeters=1.1f;
    private const int TitleHeight=72,CloseLeft=1310;
    internal const int None=-1,Body=0,Grab=1,Close=2;
    private readonly IPanelOverlay overlay;
    private ulong handle;
    private bool held,grabbing,painted;
    private Matrix4x4? world;
    private Vector3 grabHand,grabPanel;
    private int paintedHover=int.MinValue;
    private long retryAfter;
    private string lastError="";
    internal bool Visible {get;private set;}
    internal Matrix4x4? World=>world;
    internal (Vector3 Start,Vector3 End)? Pointer {get;private set;}
    internal VrCheatSheetPanel(int adapter):this(new SteamVrPanelOverlay(adapter)){}
    internal VrCheatSheetPanel(IPanelOverlay overlay){this.overlay=overlay;}
    /// <summary>Open the sheet in front of you (a fresh spot each time it opens).</summary>
    internal void Show(){Visible=true;world=null;grabbing=false;}
    internal void Hide(){Visible=false;Suspend();}
    internal void Suspend(){grabbing=false;Pointer=null;if(handle!=0)overlay.HideOverlay(handle);}
    internal static int Hit(Vector2 uv)
    {
        if(uv.X<0||uv.X>1||uv.Y<0||uv.Y>1)return None;
        float x=uv.X*Width,y=uv.Y*Height;
        if(y<=TitleHeight)return x>=CloseLeft?Close:Grab;
        return Body;
    }
    internal static Matrix4x4 Placement(Matrix4x4 head)
    {
        var forward=Vector3.TransformNormal(-Vector3.UnitZ,head);forward.Y=0;if(forward.LengthSquared()<.001f)forward=-Vector3.UnitZ;forward=Vector3.Normalize(forward);
        var right=Vector3.Cross(forward,Vector3.UnitY);
        return Matrix4x4.CreateWorld(head.Translation+forward*1.3f+right*.55f-Vector3.UnitY*.1f,forward,Vector3.UnitY);
    }
    /// <summary>Returns true while the controller points at the sheet, so its trigger belongs to the sheet.</summary>
    internal bool Step(Matrix4x4 head,Matrix4x4 origin,Matrix4x4? controller,ControllerReading input,bool interactive)
    {
        Pointer=null;
        try
        {
            if(!Visible){Suspend();return false;}
            if(Environment.TickCount64<retryAfter)return false;
            var worldHead=head*origin;world??=Placement(worldHead);
            int hovered=None;Matrix4x4? hand=controller.HasValue?controller.Value*origin:null;
            if(interactive&&hand is {} ray&&EditorPanelLayout.RayPlane(world.Value,ray.Translation,Vector3.TransformNormal(-Vector3.UnitZ,ray),out var point)&&Matrix4x4.Invert(world.Value,out var inv))
            {
                var uv=EditorVrPanel.Coordinates(Vector3.Transform(point,inv),WidthMeters,WidthMeters*Height/Width);
                hovered=Hit(uv);if(hovered!=None)Pointer=(ray.Translation,point);
            }
            if(!interactive){grabbing=false;hovered=None;}
            bool pressed=input.Select&&!held;
            if(pressed&&hovered==Close){Hide();return true;}
            if(pressed&&hovered==Grab&&hand.HasValue){grabbing=true;grabHand=hand.Value.Translation;grabPanel=world.Value.Translation;}
            if(grabbing&&input.Select&&hand.HasValue)
            {
                var next=grabPanel+hand.Value.Translation-grabHand;
                if(Vector3.Distance(next,worldHead.Translation) is >.35f and <3.5f){var value=world.Value;value.Translation=next;world=value;}
            }
            else if(!input.Select)grabbing=false;
            if(handle==0){Check(overlay.CreateOverlay("local.johnny5vr.cheatsheet."+Environment.ProcessId,"J5 Follow cheat sheet",ref handle));Check(overlay.SetOverlayInputMethod(handle,VROverlayInputMethod.None));Check(overlay.SetOverlayWidthInMeters(handle,WidthMeters));Check(overlay.SetOverlaySortOrder(handle,8));}
            int hoverKey=hovered==Body?None:hovered;
            if(!painted||hoverKey!=paintedHover)
            {
                using var bitmap=Draw(hoverKey);var bits=bitmap.LockBits(new(0,0,Width,Height),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);var pixels=new byte[Width*Height*4];
                try{for(int y=0;y<Height;y++)Marshal.Copy(bits.Scan0+y*bits.Stride,pixels,y*Width*4,Width*4);}finally{bitmap.UnlockBits(bits);}
                for(int i=0;i<pixels.Length;i+=4)(pixels[i],pixels[i+2])=(pixels[i+2],pixels[i]);var pin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
                try{Check(overlay.SetOverlayRaw(handle,pin.AddrOfPinnedObject(),Width,Height,4));}finally{pin.Free();}painted=true;paintedHover=hoverKey;
            }
            Matrix4x4.Invert(origin,out var inverse);var native=EditorVrPanel.Native(world.Value*inverse);Check(overlay.SetOverlayTransformAbsolute(handle,ETrackingUniverseOrigin.TrackingUniverseStanding,ref native));Check(overlay.ShowOverlay(handle));
            lastError="";return hovered!=None||grabbing;
        }
        catch(Exception ex){if(lastError!=ex.Message)Diagnostics.Log(ex);lastError=ex.Message;retryAfter=Environment.TickCount64+500;Suspend();return false;}
        finally{held=input.Select;}
    }

    // The sheet's text, kept beside the drawing so the help page and this window say the same thing.
    internal static readonly (string Button,string Action)[] LeftController=
    [
        ("Stick","Drive Johnny: forward/back, turn his base"),
        ("Stick click","Laser up / down (laser showing)"),
        ("Trigger","Movement ↔ Hand mode *"),
        ("A","Mirrored ↔ Unmirrored"),
        ("B","Selections menu"),
    ];
    internal static readonly (string Button,string Action)[] RightController=
    [
        ("Stick","Move and turn yourself"),
        ("Stick click","Finger tracking on / off"),
        ("Trigger","Movement ↔ Hand mode *"),
        ("A","Main menu"),
        ("B","Stop Follow (pose held) / Back"),
    ];
    internal static readonly (string Button,string Action)[] HandMode=
    [
        ("Forward / back","Open / close that hand gradually"),
        ("Hard left","Point"),
        ("Hard right","Fist"),
        ("Pull back","Let go of a Point or Fist"),
    ];
    internal static readonly (string Gesture,string Result)[] RealHands=
    [
        ("Point","Index out, others curled: his upper finger points"),
        ("Fist","Curl everything: his hand closes"),
        ("Wrist","A point or fist holds his wrist straight; it still rotates with yours"),
        ("Tracking off","Hands go to neutral, or keep the last Hand-mode pose"),
    ];

    internal static Bitmap Draw(int hovered=None)
    {
        var bitmap=new Bitmap(Width,Height);using var g=Graphics.FromImage(bitmap);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(250,14,32,28));
        using var titleFont=new Font("Segoe UI",32,FontStyle.Bold,GraphicsUnit.Pixel);using var head=new Font("Segoe UI",27,FontStyle.Bold,GraphicsUnit.Pixel);
        using var key=new Font("Consolas",26,FontStyle.Bold,GraphicsUnit.Pixel);using var text=new Font("Segoe UI",26,FontStyle.Regular,GraphicsUnit.Pixel);using var note=new Font("Segoe UI",22,FontStyle.Italic,GraphicsUnit.Pixel);
        using var bar=new SolidBrush(hovered==Grab?Color.FromArgb(255,46,92,74):Color.FromArgb(255,32,66,54));
        using var accent=new SolidBrush(Color.FromArgb(255,169,232,184));using var dim=new SolidBrush(Color.FromArgb(255,111,156,132));using var ink=new SolidBrush(Color.FromArgb(255,226,236,230));
        using var rule=new Pen(Color.FromArgb(255,63,90,75),2);using var edge=new Pen(Color.FromArgb(255,95,126,106),4);
        g.FillRectangle(bar,0,0,Width,TitleHeight);
        g.DrawString("FOLLOW CONTROLS  ·  Hold Trigger here to move",titleFont,accent,26,16);
        if(hovered==Close)g.FillRectangle(Brushes.DarkRed,CloseLeft,0,Width-CloseLeft,TitleHeight);
        using(var cross=new Font("Segoe UI",44,FontStyle.Bold,GraphicsUnit.Pixel))g.DrawString("×",cross,Brushes.White,CloseLeft+28,2);
        g.DrawRectangle(edge,2,2,Width-4,Height-4);
        float Table(string heading,(string,string)[] rows,float x,float y,float keyWidth,float width)
        {
            g.DrawString(heading,head,accent,x,y);y+=42;
            foreach(var (k,v) in rows)
            {
                g.DrawLine(rule,x,y,x+width,y);
                g.DrawString(k,key,accent,x,y+8);
                var size=g.MeasureString(v,text,(int)(width-keyWidth));
                g.DrawString(v,text,ink,new RectangleF(x+keyWidth,y+8,width-keyWidth,size.Height+4));
                y+=Math.Max(44,size.Height+16);
            }
            return y;
        }
        float column=(Width-26*3)/2f;
        g.DrawString("WHILE FOLLOWING  ·  Movement mode",head,dim,26,90);
        float left=Table("LEFT CONTROLLER",LeftController,26,134,200,column);
        float right=Table("RIGHT CONTROLLER",RightController,26*2+column,134,200,column);
        float y=Math.Max(left,right)+4;
        g.DrawString("* When the laser is lowered, the trigger fires a laser preview instead.",note,dim,26,y);y+=48;
        g.DrawLine(rule,26,y,Width-26,y);y+=14;
        float hand=Table("HAND MODE  ·  each stick works one hand",HandMode,26,y,245,column);
        g.DrawString("Left stick: his left hand; right stick: his right (swapped when Mirrored). In Hand mode the sticks don't drive or move you.",note,dim,new RectangleF(26,hand+4,column,90));
        Table("YOUR REAL HANDS",RealHands,26*2+column,y,215,column);
        return bitmap;
    }
    private static void Check(EVROverlayError error){if(error!=EVROverlayError.None)throw new InvalidOperationException("Cheat sheet: "+error);}
    public void Dispose(){if(handle!=0)overlay.DestroyOverlay(handle);overlay.Dispose();}
}
