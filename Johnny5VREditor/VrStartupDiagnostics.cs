using System.IO;
namespace ServoAnimator;
internal static class VrStartupDiagnostics
{
    private static int streamErrors;
    internal static void Start()
    {
        Write("VR Editor starting",null);
        AppDomain.CurrentDomain.ProcessExit+=(_,_)=>Write("VR Editor process exiting",null);
        AppDomain.CurrentDomain.FirstChanceException+=(_,e)=>
        {
            if(e.Exception is EndOfStreamException&&Interlocked.Increment(ref streamErrors)<=8)Write("End of stream",e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>Write("Unhandled startup failure",e.ExceptionObject as Exception);
    }
    internal static void Write(string context,Exception error)
    {
        try
        {
            string parent=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,".."));
            string home=File.Exists(Path.Combine(parent,"Johnny5VR.portable"))?parent:AppContext.BaseDirectory;
            string folder=Path.Combine(home,"Diagnostics");Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder,"editor.log"),$"{DateTimeOffset.Now:O} {context} · {typeof(Program).Assembly.GetName().Version} · {AppContext.BaseDirectory}\n{error}\n");
        }
        catch { /* Diagnostics must not alter startup or hide the original exception. */ }
    }
}

