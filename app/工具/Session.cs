using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using OleData=System.Runtime.InteropServices.ComTypes.IDataObject;

// ABI from WebView2.h 1.0.4370.26, nine methods in the parent interfaces.
[ComImport, Guid("9570570e-4d76-4361-9ee1-f04d0dbdfb1e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface CompositionDrop {
    void _VtblGap1_9();
    void DragEnter([MarshalAs(UnmanagedType.Interface)] OleData data,uint keys,Point p,ref uint effect);
    void DragLeave();
    void DragOver(uint keys,Point p,ref uint effect);
    void Drop([MarshalAs(UnmanagedType.Interface)] OleData data,uint keys,Point p,ref uint effect);
}
class PassiveHost:Form {
    protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000;return p;}}
    protected override bool ShowWithoutActivation {get{return true;}}
}
class WebSession {
    static async Task Insert(CoreWebView2CompositionController ctl, Point p, string text,Func<bool> valid){
        var f=typeof(CoreWebView2CompositionController).GetField("_rawNative",BindingFlags.NonPublic|BindingFlags.Instance);
        if(f==null)throw new Exception("sdk_mismatch");
        var target=(CompositionDrop)f.GetValue(ctl);
        var data=new DataObject();
        data.SetData(DataFormats.UnicodeText,false,text);
        uint effect=1;target.DragEnter(data,1,p,ref effect);
        try {
            await Task.Delay(160);
            effect=1;target.DragOver(1,p,ref effect);
            await Task.Delay(180);
            for(int i=0;i<12;i++){effect=1;target.DragOver(1,p,ref effect);if((effect&1)!=0)break;await Task.Delay(100);} if(!valid())throw new Exception("page_changed");if((effect&1)==0)throw new Exception("drop_refused");
        }catch{target.DragLeave();throw;}
        effect=1;target.Drop(data,0,p,ref effect);
        GC.KeepAlive(data);
    }
    static void Click(CoreWebView2CompositionController ctl, Point p){
        ctl.SendMouseInput(CoreWebView2MouseEventKind.Move,0,0,p);
        ctl.SendMouseInput(CoreWebView2MouseEventKind.LeftButtonDown,CoreWebView2MouseEventVirtualKeys.LeftButton,0,p);
        ctl.SendMouseInput(CoreWebView2MouseEventKind.LeftButtonUp,0,0,p);
    }
    static bool Allowed(string url){
        Uri u;return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo==""&&!String.IsNullOrEmpty(u.Host);
    }
    static bool ValidUrl(string url,string start,bool demo){
        if(demo)return url=="about:blank";
        return Allowed(url)&&new Uri(url).GetLeftPart(UriPartial.Authority)==new Uri(start).GetLeftPart(UriPartial.Authority);
    }
    static readonly string Actions=ReadActions();
    static string ReadActions(){
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Actions")))return reader.ReadToEnd();
    }
    static async Task<string> Operate(CoreWebView2 web,string payload,int timeout,Func<bool> valid){
        string safe=Convert.ToBase64String(Convert.FromBase64String(payload));
        var watch=System.Diagnostics.Stopwatch.StartNew();
        do{
            if(!valid())throw new Exception("page_changed");
            var value=await web.ExecuteScriptAsync(Actions+"('"+safe+"')");
            if(value!="false")return value;
            await Task.Delay(200);
        }while(watch.ElapsedMilliseconds<timeout);
        return "{\"error\":\"wait_timeout\"}";
    }
    static async Task<byte[]> Shot(CoreWebView2 web){
        using(var png=new MemoryStream()){
            var op=web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,png);
            if(await Task.WhenAny(op,Task.Delay(5000))!=op)throw new Exception("preview_timeout");
            await op;
            return png.ToArray();
        }
    }
    static async Task Run(Form host,string start,bool demo,string profile){
        var env=await CoreWebView2Environment.CreateAsync(null,profile);
        var ctl=await env.CreateCoreWebView2CompositionControllerAsync(host.Handle);
        try{
            ctl.Bounds=new Rectangle(0,0,1440,1080);
            ctl.IsVisible=true;
            var web=ctl.CoreWebView2;
            if(start==StartPage.Url)StartPage.Attach(web,env);
            var cfg=web.Settings;
            cfg.AreHostObjectsAllowed=false;cfg.IsWebMessageEnabled=false;
            cfg.AreDevToolsEnabled=false;cfg.AreDefaultScriptDialogsEnabled=false;
            cfg.IsGeneralAutofillEnabled=false;cfg.IsPasswordAutosaveEnabled=false;
            bool blocked=false,loaded=false;
            int generation=0;
            web.ProcessFailed+=(s,e)=>blocked=true;
            web.ScriptDialogOpening+=(s,e)=>blocked=true;
            web.BasicAuthenticationRequested+=(s,e)=>{e.Cancel=true;blocked=true;};
            web.ClientCertificateRequested+=(s,e)=>{e.Cancel=true;blocked=true;};
            web.PermissionRequested+=(s,e)=>{e.State=CoreWebView2PermissionState.Deny;e.SavesInProfile=false;};
            web.DownloadStarting+=(s,e)=>e.Cancel=true;
            web.LaunchingExternalUriScheme+=(s,e)=>e.Cancel=true;
            web.NewWindowRequested+=(s,e)=>{e.Handled=true;blocked=true;};
            web.NavigationStarting+=(s,e)=>{
                loaded=false;
                generation++;
                bool allowed=demo?generation==1&&e.Uri.StartsWith("data:text/html"):ValidUrl(e.Uri,start,false);
                if(!allowed){e.Cancel=true;blocked=true;}
            };
            web.NavigationCompleted+=(s,e)=>{loaded=e.IsSuccess;if(!loaded)blocked=true;};
            web.SourceChanged+=(s,e)=>generation++;
            if(demo){
                using(var file=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Demo")))
                    web.NavigateToString(file.ReadToEnd());
            }else web.Navigate(start);
            string result="ready";string summary="null";

            for(int frame=1;frame<=500;frame++){
                for(int i=0;i<180&&!loaded&&!blocked;i++)await Task.Delay(100);
                await Task.Delay(demo?350:frame==1?2200:result=="wait"||result=="read"?50:550);
                int gen=generation;
                string location=web.Source;
                Func<bool> valid=()=>!blocked&&loaded&&gen==generation&&web.Source==location&&ValidUrl(location,start,demo)
                    &&(demo||!System.Text.RegularExpressions.Regex.IsMatch(web.DocumentTitle,"验证|登录|安全检查|访问异常"));
                if(!valid())throw new Exception(!loaded&&!blocked?"load_timeout":"manual_review");
                var image=await Shot(web);
                if(!valid())throw new Exception("page_changed");
                string token=Guid.NewGuid().ToString("N");
                Console.Write("OK "+token+" "+result);
                foreach(var info in env.GetProcessInfos())Console.Write(" "+info.ProcessId);
                Console.WriteLine();
                Console.WriteLine(location.Split('?','#')[0]);
                Console.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(web.DocumentTitle)));
                Console.WriteLine(Convert.ToBase64String(image));Console.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(summary)));
                summary="null";if(frame==500)return;
                var read=Task.Run(()=>Console.ReadLine());
                if(await Task.WhenAny(read,Task.Delay(600000))!=read)return;
                var line=await read;
                if(line==null||line=="quit")return;
                var a=line.Split(' ');
                if(a.Length<2||a[0]!=token)throw new Exception("stale_frame");
                if(a[1]=="view"){result="view";continue;}
                if(a[1]=="op"&&a.Length==5){
                    if(!demo&&new Uri(location).Host.EndsWith("zhipin.com",StringComparison.OrdinalIgnoreCase))throw new Exception("use_preview");
                    int timeout;
                    if(!int.TryParse(a[3],out timeout)||timeout<0||timeout>30000)throw new Exception("invalid_timeout");
                    result=a[2];
                    summary=await Operate(web,a[4],timeout,valid);
                    if(result!="submit"&&!valid())throw new Exception("page_changed");
                    continue;
                }
                if(a[1]=="down"||a[1]=="up"){
                    if(!valid())throw new Exception("page_changed");
                    ctl.SendMouseInput(CoreWebView2MouseEventKind.Wheel,0,unchecked((uint)(a[1]=="down"?-600:600)),new Point(690,620));
                    result="scrolled";continue;
                }
                int x,y;
                if(!((a[1]=="click"&&a.Length==4)||(a[1]=="text"&&a.Length==5))
                    ||!int.TryParse(a[2],out x)||!int.TryParse(a[3],out y)
                    ||x<0||x>=1440||y<0||y>=1080)throw new Exception("invalid_action");
                if(!valid()||!System.Linq.Enumerable.SequenceEqual(image,await Shot(web))||!valid()){
                    result="changed_no_action";continue;
                }
                var point=new Point(x,y);
                if(a[1]=="click"){
                    Click(ctl,point);
                    result="clicked";
                }else{

                    string text=new UTF8Encoding(false,true).GetString(Convert.FromBase64String(a[4]));
                    if(String.IsNullOrWhiteSpace(text)||text.Length>2000||text.IndexOf('\0')>=0)throw new Exception("invalid_text");
                    await Insert(ctl,point,text,valid);
                    result="drop_requested";
                }
            }
        } finally {ctl.Close();}
    }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static int Main(string[] args){
        if(args.Length!=1)return 2;
        bool demo=args[0]=="--test";
        if(args[0]=="--home")args[0]=StartPage.Url;
        if(!demo&&!Allowed(args[0]))return 2;
        var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalWebView2",demo||args[0]==StartPage.Url?"InputTestProfile":"BrowserProfile");
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
        SetProcessDPIAware();Application.EnableVisualStyles();int code=1;
        using(var host=new PassiveHost()){
            host.Enabled=false;host.ShowInTaskbar=false;host.ClientSize=new Size(1440,1080);
            var h=host.Handle;
            host.BeginInvoke((Action)(async ()=>{
                try{await Run(host,args[0],demo,profile);code=0;}
                catch(Exception e){Console.WriteLine("ERROR "+(e.GetType()==typeof(Exception)?e.Message:e.GetType().Name));}
                finally{Application.ExitThread();}
            }));
            Application.Run();
        }
        return code;
    }
}
