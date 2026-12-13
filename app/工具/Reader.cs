using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
public class Reader:Form {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 const string Home=StartPage.Url;
 static readonly string Profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LocalWebView2","BrowserProfile");
 static Color C(int hex){return Color.FromArgb(255,Color.FromArgb(hex));}
 static readonly Color navy=C(0x0c172a),slate=C(0x192b43),ink=C(0xe3eefb),mint=C(0x72eddb),muted=C(0xa2b5ce),well=C(0x0f1e33);
 class Page {public int stage;public string url,title;public BrowserPane view;}
 readonly Timer pulse=new Timer{Interval=40};
 int phase;
 void SetStage(Page p,int stage){
  if(IsDisposed||Disposing||!pages.Contains(p))return;
  p.stage=stage;
  pulse.Enabled=pages.Exists(t=>t.stage>0);
  bar.Invalidate();
 }
 readonly List<Page> pages=new List<Page>();
 readonly Panel body=new Panel{Dock=DockStyle.Fill};
 readonly TextBox address=new TextBox{BorderStyle=BorderStyle.None,BackColor=well,ForeColor=ink};
 readonly ToolTip tip=new ToolTip();
 readonly ContextMenuStrip menu=new ContextMenuStrip();
 readonly Queue<string> pending=new Queue<string>();
 CoreWebView2Environment env;
 Page active;
 Strip bar;
 float scale;
 int U(int n){return (int)Math.Round(n*scale);}
 static bool Safe(string s){Uri u;return s=="about:blank"||(Uri.TryCreate(s,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.UserInfo.Length==0&&u.Host.Length>0);}
 void Note(string s){if(Visible&&!IsDisposed&&s!="页面已加载")tip.Show(s,bar,U(165),bar.Height,3300);}
 void ShowAddress(){address.Text=active==null||active.url==Home?"":active.url;address.SelectionStart=0;SyncBox();}
 void SelectPage(Page p){
  if(active!=null&&active!=p&&active.view!=null)active.view.Hide();
  active=p;
  ShowAddress();bar.Update();
  if(p!=null&&p.view!=null){p.view.BringToFront();p.view.Show();p.view.Focus();}
  ShowAddress();
 }
 void Open(string url){
  if(IsDisposed||!Safe(url))return;
  if(env==null){pending.Enqueue(url);return;}
  if(pages.Count>=15){Note("最多打开 15 个标签页");return;}
  bool pinned=pages.Count==0;
  var p=new Page{url=url,title=pinned?"首页":url==Home?"新标签页":"正在加载"};
  p.view=new BrowserPane(env,url,(u,t)=>{if(!IsDisposed&&Safe(u))BeginInvoke((Action)(()=>Open(u)));},
   (u,t)=>{if(!pages.Contains(p))return;if(Safe(u))p.url=u;
    p.title=pinned?"首页":p.url==Home?"新标签页":String.IsNullOrWhiteSpace(t)?"正在加载":t;
    if(active==p&&!address.Focused)ShowAddress();bar.Invalidate();},Note);
  p.view.LoadingStage=stage=>SetStage(p,stage);
  p.view.PinnedHome=pinned;pages.Add(p);SetStage(p,1);p.view.Visible=false;p.view.Dock=DockStyle.Fill;body.Controls.Add(p.view);SelectPage(p);
 }
 void ClosePage(Page p){
  if(p==null)return;int i=pages.IndexOf(p);if(i<=0)return;
  SetStage(p,0);pages.RemoveAt(i);if(p.view!=null)p.view.Dispose();
  if(active==p){active=null;SelectPage(pages[Math.Min(i,pages.Count-1)]);}
  bar.Invalidate();
 }
 void Go(){
  string s=address.Text.Trim();if(s=="")s=Home;
  if(!s.Contains("://")&&s!="about:blank")s=s.Contains(".")&&!System.Text.RegularExpressions.Regex.IsMatch(s,@"\s|^(\d+\.)+\d+$")?"https://"+s:"https://www.baidu.com/s?wd="+Uri.EscapeDataString(s);
  if(!Safe(s)){Note("请使用 HTTPS 地址");return;}
  bar.Focus();
  if(s==Home&&pages.Count>0){SelectPage(pages[0]);return;}
  if(active==null||active.view.PinnedHome)Open(s);else active.view.Go(s);
 }
 static string SaveImage(string dir,byte[] bytes){
  Directory.CreateDirectory(dir);
  string name=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".png";
  using(var file=new FileStream(Path.Combine(dir,name),FileMode.CreateNew,FileAccess.Write))file.Write(bytes,0,bytes.Length);
  return name;
 }
 async void SavePreview(){
  if(active==null)return;
  try{using(var data=new MemoryStream()){await active.view.SavePreview(data);string file=SaveImage(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"截图"),data.ToArray());Note("已保存到 webview2 / 截图 / "+file);}}
  catch(Exception e){Note("截图失败 "+e.Message);}
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys k){
  if(k==(Keys.Control|Keys.L)){Edit();return true;}
  if(k==(Keys.Control|Keys.W)){ClosePage(active);return true;}
  if(k==(Keys.Control|Keys.T)){Open(Home);return true;}
  if(k==(Keys.Control|Keys.Shift|Keys.S)){SavePreview();return true;}
  if((k==(Keys.Control|Keys.Tab)||k==(Keys.Control|Keys.Shift|Keys.Tab))&&pages.Count>0){
   int delta=(k&Keys.Shift)!=0?-1:1;
   SelectPage(pages[(pages.IndexOf(active)+pages.Count+delta)%pages.Count]);return true;
  }
  return base.ProcessCmdKey(ref msg,k);
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x83){m.Result=IntPtr.Zero;return;}
  if(m.Msg==0x84&&bar!=null){
   Point p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
   int b=WindowState==FormWindowState.Maximized?0:U(5);
   bool l=p.X<b,r=p.X>=ClientSize.Width-b,t=p.Y<b,d=p.Y>=ClientSize.Height-b;
   int hit=t?(l?13:r?14:12):d?(l?16:r?17:15):l?10:r?11:bar.Bounds.Contains(p)&&bar.Hit(new Point(p.X-bar.Left,p.Y-bar.Top))<0?2:1;
   m.Result=(IntPtr)hit;return;
  }
  base.WndProc(ref m);
 }
 protected override void OnResize(EventArgs e){
  base.OnResize(e);
  if(bar==null||WindowState==FormWindowState.Minimized)return;
  int edge=WindowState==FormWindowState.Maximized?Math.Max(0,(Width-Screen.FromControl(this).WorkingArea.Width)/2):U(1);
  var pad=new Padding(edge);if(Padding!=pad)Padding=pad;
 }
 class Strip:Control{
  Reader f;
  int hover=-1,pressed=-1;
  const int Add=40,Min=41,Max=42,Exit=43,Back=44,Fwd=45,Reload=46,House=47,More=48,Field=49;
  public Strip(Reader form){
   f=form;Dock=DockStyle.Top;Height=f.U(85);BackColor=navy;
   SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.UserPaint|ControlStyles.Selectable,true);
   Controls.Add(f.address);
  }
  int W{get{return (int)(Width/f.scale);}}
  int PinWidth{get{return W<840&&f.pages.Count>9?64:96;}}
  int Room{get{return W-222-PinWidth;}}
  int Count{get{return Math.Max(1,f.pages.Count-1);}}
  int Bonus{get{return Room/Count<75&&f.pages.IndexOf(f.active)>0?Math.Min(90,Math.Max(0,Room-20*Count)):0;}}
  int Cell{get{return Math.Max(18,Math.Min(220,(Room-Bonus)/Count));}}
  int TabX(int i){if(i==0)return 48;int selected=f.pages.IndexOf(f.active);return 48+PinWidth+Cell*(i-1)+(selected>0&&i>selected?Bonus:0);}
  int NewX{get{return TabX(f.pages.Count);}}
  public bool TestAdd(){
   int x=f.U(NewX+18),y=f.U(23);
   if(Hit(new Point(x,y))!=Add||Hit(new Point(f.U(TabX(1)-12),y))!=0)return false;
   int count=f.pending.Count;
   var mouse=new MouseEventArgs(MouseButtons.Left,1,x,y,0);
   OnMouseDown(mouse);OnMouseUp(mouse);
   return f.pending.Count==count+1&&f.pending.Dequeue()==Home;
  }
  public int Hit(Point p){
   int x=(int)(p.X/f.scale),y=(int)(p.Y/f.scale);
   if(x<0||x>=W||y<0||y>=85)return -1;
   if(y<40){
    if(x>=W-138)return Min+(x-W+138)/46;
    if(y<5)return -1;
    if(x>=NewX&&x<NewX+36)return Add;
    if(x>=48&&x<NewX)for(int i=0;i<f.pages.Count;i++){int right=TabX(i+1);if(x<right)return i*2+((i>0&&x>=right-26&&right-TabX(i)>=65)?1:0);}
    return -1;
   }
   if(x>=W-48)return More;
   if(x<150)return Back+Math.Min(3,Math.Max(0,(x-7)/36));
   return Field;
  }
  protected override void WndProc(ref Message m){
   if(m.Msg==0x84&&f!=null){var p=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
    if(Hit(p)<0||(f.WindowState!=FormWindowState.Maximized&&(p.Y<4||p.X<4||p.X>=Width-4))){m.Result=(IntPtr)(-1);return;}}
   base.WndProc(ref m);
  }
  protected override void OnResize(EventArgs e){
   base.OnResize(e);if(f==null||Width<250)return;
   int h=f.address.PreferredHeight;f.address.SetBounds(f.U(187),f.U(62)-h/2,Width-f.U(255),h);
  }
  protected override void OnMouseMove(MouseEventArgs e){
   int n=Hit(e.Location);if(n==hover)return;hover=n;Invalidate();
   string[] tips={"新标签页  Ctrl+T","最小化","最大化 / 还原","关闭","后退","前进","刷新","首页","更多",""};
   f.tip.SetToolTip(this,n>=Add?tips[n-Add]:n<0?"":n%2==1?"关闭标签页":f.pages[n/2].title);
  }
  protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){pressed=Hit(e.Location);}
  protected override void OnMouseUp(MouseEventArgs e){
   int n=Hit(e.Location);if(n<0||n!=pressed)return;pressed=-1;
   if(n<Add){Page p=f.pages[n/2];if(e.Button==MouseButtons.Middle||n%2==1&&e.Button==MouseButtons.Left)f.ClosePage(p);else if(e.Button==MouseButtons.Left)f.SelectPage(p);return;}
   if(e.Button!=MouseButtons.Left)return;
   switch(n){
    case Add:f.Open(Home);break;
    case Min:f.WindowState=FormWindowState.Minimized;break;
    case Max:f.WindowState=f.WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;break;
    case Exit:f.Close();break;
    case Field:f.Edit();break;
    case More:f.menu.Show(this,new Point(Width-f.menu.PreferredSize.Width-6,Height));break;
    default:if(f.active!=null){var v=f.active.view;if(n==Back)v.Back();if(n==Fwd)v.Forward();if(n==Reload)v.ReloadPage();if(n==House)f.SelectPage(f.pages[0]);}break;
   }
  }
  static void Pill(Graphics g,Color c,int x,int y,int w,int h,int r){
   using(var p=new GraphicsPath())using(var b=new SolidBrush(c)){
    int d=r*2;p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();g.FillPath(b,p);
   }
  }
  void Label(Graphics g,string s,int x,int y,int w,Color c){
   if(w<8)return;
   using(var b=new SolidBrush(c))using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
   using(var font=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel))g.DrawString(s,font,b,new RectangleF(x,y-13,w,26),fmt);
  }
  static void Cross(Graphics g,Pen p,int x,int y,int r){g.DrawLine(p,x-r,y-r,x+r,y+r);g.DrawLine(p,x-r,y+r,x+r,y-r);}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(navy);g.ScaleTransform(f.scale,f.scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
   using(var b=new SolidBrush(slate))g.FillRectangle(b,0,40,W+2,46);
   g.DrawIcon(f.Icon,new Rectangle(10,9,25,25));
   using(var pen=new Pen(ink,1.55f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
    for(int i=0;i<f.pages.Count;i++){
     var page=f.pages[i];bool on=page==f.active;int x=TabX(i),span=TabX(i+1)-x;
     if(on||hover==i*2||hover==i*2+1){
      Pill(g,on?slate:C(0x14263d),x,6,span-2,34,10);
      if(on)using(var b=new SolidBrush(slate))g.FillRectangle(b,x,25,span-2,16);
     }
     if(page.stage>0){
      int cx=x+(span<65?span/2:16);
      pen.Color=C(0x39536d);pen.Width=2;g.DrawEllipse(pen,cx-6,17,12,12);
      pen.Color=mint;g.DrawArc(pen,cx-6,17,12,12,(f.phase*15)%360,230);
      if(span<65)continue;
     }
     if(i==0){
      if(page.stage>0){Label(g,"首页",x+32,23,span-35,ink);continue;}
      int cx=x+(span>80?22:12);
      pen.Color=mint;pen.Width=1.45f;
      g.DrawLines(pen,new[]{new Point(cx-7,22),new Point(cx,16),new Point(cx+7,22)});
      g.DrawLines(pen,new[]{new Point(cx-5,21),new Point(cx-5,29),new Point(cx+5,29),new Point(cx+5,21)});
      Label(g,"首页",cx+13,23,span-26,on?ink:muted);
      continue;
     }
     int offset=9;
     if(page.stage>0)offset=29;else if(span>150){using(var b=new SolidBrush(on?mint:muted))g.FillEllipse(b,x+13,20,7,7);offset=27;}
     if(span<45)Label(g,(i+1).ToString(),x+3,23,span-3,muted);else Label(g,page.title,x+offset,23,span-offset-(span>=65?31:7),on?ink:muted);
     if(span>=65){
      if(hover==i*2+1)Pill(g,C(0x354d65),x+span-27,13,20,20,7);
      pen.Color=muted;pen.Width=1.3f;Cross(g,pen,x+span-17,23,4);
     }
    }
    for(int i=Add;i<=More;i++){
     int x=i==Add?NewX+18:i<=Exit?W-115+46*(i-Min):i==More?W-25:25+(i-Back)*36;
     int y=i==Add?23:i<=Exit?20:62;
     if(hover==i)Pill(g,i==Exit?C(0xd54b61):C(0x304862),x-16,y-15,32,30,8);
     pen.Color=ink;pen.Width=i>=Min&&i<=Exit?1.2f:1.65f;
     switch(i){
      case Add:Pill(g,hover==Add?C(0x326377):C(0x1b394b),x-14,y-14,28,28,9);pen.Color=mint;pen.Width=2;g.DrawLine(pen,x-6,y,x+6,y);g.DrawLine(pen,x,y-6,x,y+6);break;
      case Min:g.DrawLine(pen,x-5,y,x+5,y);break;
      case Max:if(f.WindowState==FormWindowState.Maximized){g.DrawLines(pen,new[]{new Point(x-3,y-4),new Point(x-3,y-6),new Point(x+6,y-6),new Point(x+6,y+3),new Point(x+4,y+3)});g.DrawRectangle(pen,x-6,y-3,9,9);}else g.DrawRectangle(pen,x-5,y-5,10,10);break;
      case Exit:Cross(g,pen,x,y,5);break;
      case Back:case Fwd:int d=i==Back?1:-1;g.DrawLine(pen,x-7*d,y,x+7*d,y);g.DrawLine(pen,x-7*d,y,x-d,y-6);g.DrawLine(pen,x-7*d,y,x-d,y+6);break;
      case Reload:g.DrawArc(pen,x-7,y-7,14,14,5,312);g.DrawLine(pen,x+6,y-4,x+6,y-9);g.DrawLine(pen,x+6,y-4,x+1,y-4);break;
      case House:g.DrawPolygon(pen,new[]{new Point(x-7,y-1),new Point(x,y-7),new Point(x+7,y-1),new Point(x+7,y+6),new Point(x+2,y+6),new Point(x+2,y+1),new Point(x-2,y+1),new Point(x-2,y+6),new Point(x-7,y+6)});break;
      case More:using(var b=new SolidBrush(ink))for(int k=-1;k<=1;k++)g.FillEllipse(b,x+k*6-1.5f,y-1.5f,3,3);break;
     }
    }
    if(f.active!=null&&f.active.stage>0){
     int start=154, width=W-206;
     float fraction=f.active.stage==1?.22f:f.active.stage==2?.57f:.86f;
     int length=(int)(width*fraction);
     using(var grad=new LinearGradientBrush(new Rectangle(start,82,length,2),C(0x438cff),mint,0f))
      g.FillRectangle(grad,start,82,length,2);
     float light=start+(length-5)*(f.phase%30)/30f;
     using(var glow=new SolidBrush(Color.FromArgb(160,230,255,254)))g.FillRectangle(glow,light,82,5,2);
    }
    if(f.address.Focused)Pill(g,mint,153,45,W-204,34,17);
    Pill(g,well,154,46,W-206,32,16);pen.Color=muted;pen.Width=1.45f;
    g.DrawEllipse(pen,168,55,10,10);g.DrawLine(pen,177,64,181,68);
    if(!f.address.Visible||!f.Visible)Label(g,f.address.Text==""?"搜索网页或输入网址":f.address.Text,186,62,W-263,f.address.Text==""?muted:ink);
   }
  }
 }
 void SyncBox(){address.Visible=address.Focused||address.Text.Length>0;bar.Invalidate();}
 void Edit(){address.Visible=true;address.Focus();address.SelectAll();}
 Reader(string start){
  AutoScaleMode=AutoScaleMode.None;
  using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);Text="webview2";BackColor=navy;Font=new Font("Microsoft YaHei UI",9);
  StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(U(700),U(400));
  var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
  Size=new Size(Math.Min(U(1380),screen.Width),Math.Min(U(940),screen.Height));
  address.Font=new Font("Microsoft YaHei UI",10);bar=new Strip(this);
  address.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Go();}if(e.KeyCode==Keys.Escape){ShowAddress();bar.Focus();}};
  address.GotFocus+=delegate{bar.Invalidate();};
  address.LostFocus+=delegate{if(!Disposing&&!IsDisposed)ShowAddress();};
  menu.ShowImageMargin=false;menu.Font=Font;
  menu.Items.Add("保存页面截图    Ctrl+Shift+S",null,(o,e)=>SavePreview());
  menu.Items.Add("停止加载",null,(o,e)=>{if(active!=null)active.view.StopPage();});
  menu.Items.Add("关闭标签页    Ctrl+W",null,(o,e)=>ClosePage(active));
  menu.Opening+=delegate{menu.Items[2].Enabled=pages.Count>1&&active!=pages[0];};
  body.BackColor=navy;
  pulse.Tick+=delegate{phase=(phase+1)%120;if(WindowState!=FormWindowState.Minimized)bar.Invalidate();};
  Disposed+=delegate{pulse.Dispose();};
  Controls.Add(body);Controls.Add(bar);SyncBox();
  Shown+=async delegate{
   Open(Home);if(start!=Home)Open(start);
   try{env=await CoreWebView2Environment.CreateAsync(null,Profile);if(!IsDisposed)while(pending.Count>0)Open(pending.Dequeue());}
   catch(Exception ex){Note("浏览器启动失败 "+ex.Message);}
  };
 }
 [STAThread] static int Main(string[] a){
  SetProcessDPIAware();Application.EnableVisualStyles();
  using(var f=new Reader(a.Length==1&&Safe(a[0])?a[0]:Home)){
   if(a.Length>0&&a[0]=="--selftest"){
    var handle=f.Handle;var h=f.bar.Handle;
    foreach(int w in new[]{900,1440,2560,700}){
     f.ClientSize=new Size(w,500);
     f.pages.Clear();for(int i=0;i<(w==700?15:w==1440?3:1);i++)f.pages.Add(new Page{title=i==0?"首页":i==1?"GitHub":"Python",url=i==1?"https://github.com/":Home});
     f.SelectPage(f.pages[w==1440?1:0]);
     if(f.body.Top!=f.bar.Bottom||f.address.Bottom>f.bar.Height||f.address.Top<f.U(44))return 3;
     if(f.bar.Hit(new Point(f.U(25),f.U(62)))!=44||f.bar.Hit(new Point(f.bar.Width-f.U(20),f.U(22)))!=43||f.bar.Hit(new Point(f.U(61),f.U(23)))!=0)return 4;
     var first=f.pages[0];f.ClosePage(first);
     if(first!=f.pages[0]||!f.bar.TestAdd())return 5;
     f.SetStage(f.active,2);
     if(!f.pulse.Enabled)return 6;
     if(a.Length==2)using(var bmp=new Bitmap(f.bar.Width,f.bar.Height)){f.bar.DrawToBitmap(bmp,f.bar.ClientRectangle);bmp.Save(Path.Combine(a[1],"top"+w+".png"),System.Drawing.Imaging.ImageFormat.Png);}
     f.SetStage(f.active,0);
     if(f.pulse.Enabled)return 7;
    }
    return 0;
   }
   Application.Run(f);return 0;
  }
 }
}

