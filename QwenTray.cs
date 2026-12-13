using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Net;
using System.IO;
using System.Web.Script.Serialization;
using System.Threading;
class Tray {
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
 static NotifyIcon tray=new NotifyIcon();
 static Icon[] icons=new Icon[4];
 static string[] labels={"Ollama offline","No model loaded","Loaded / idle","Processing (estimated)"};
 static Color[] colors={Color.Tomato,Color.FromArgb(42,47,58),Color.Gold,Color.SpringGreen};
 static string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QwenTray","status.txt");
 static string last="";
 static Dictionary<int,double> cpu=new Dictionary<int,double>();
 static Dictionary<string,long> gpu=new Dictionary<string,long>();
 static Stopwatch clock=Stopwatch.StartNew();
 static long prev;
 static Icon Make(int i){
 using(Bitmap b=new Bitmap(64,64)){
 using(Graphics g=Graphics.FromImage(b)){
 g.SmoothingMode=SmoothingMode.AntiAlias;
 g.FillEllipse(Brushes.White,1,1,62,62);
 using(var brush=new SolidBrush(colors[i]))g.FillEllipse(brush,5,5,54,54);
 using(var p=new Pen(Color.Black,7)){
 if(i==0){g.DrawLine(p,21,21,43,43);g.DrawLine(p,21,43,43,21);}
 if(i==1)g.FillRectangle(Brushes.White,18,29,28,6);
 if(i==2){g.DrawLine(p,25,20,25,44);g.DrawLine(p,39,20,39,44);}
 if(i==3)g.FillPolygon(Brushes.Black,new Point[]{new Point(23,15),new Point(49,32),new Point(23,49)});
 }}
 IntPtr h=b.GetHicon();try{using(Icon t=Icon.FromHandle(h))return (Icon)t.Clone();}finally{DestroyIcon(h);}
 }}
 static bool Busy(){
 long now=clock.ElapsedMilliseconds,dt=Math.Max(1,now-prev);prev=now;
 var cp=new Dictionary<int,double>();var gp=new Dictionary<string,long>();bool busy=false;
 foreach(string name in new[]{"ollama","llama-server"}) foreach(var p in Process.GetProcessesByName(name))using(p)try{
 if(name=="llama-server" && p.MainModule.FileName.IndexOf(@"\Ollama\",StringComparison.OrdinalIgnoreCase)<0)continue; double v=p.TotalProcessorTime.TotalMilliseconds,old;
 if(cpu.TryGetValue(p.Id,out old)&&v-old>dt*.18)busy=true;
 cp[p.Id]=v;
 }catch{}
 cpu=cp;
 try{
 var data=new PerformanceCounterCategory("GPU Engine").ReadCategory()["Running Time"];
 foreach(string key in data.Keys){
 if(!key.StartsWith("pid_"))continue;
 int id;if(!int.TryParse(key.Split('_')[1],out id)||!cp.ContainsKey(id))continue;
 long v=data[key].RawValue,old;
 if(gpu.TryGetValue(key,out old)&&v-old>dt*500)busy=true;
 gp[key]=v;
 }
 }catch{}
 gpu=gp;return busy;
 }
 static string shown=null, stopping=null;
 static int current;
 static async void Unload(string model){
 if(stopping!=null)return;
 if(current==3 && MessageBox.Show("Ollama appears busy. Unloading "+model+" may interrupt a response. Continue?","Unload model",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
 stopping=model;
 try{
 await System.Threading.Tasks.Task.Run(delegate{
 var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\Ollama\ollama.exe");
 if(!System.Text.RegularExpressions.Regex.IsMatch(model,@"^[a-zA-Z0-9][a-zA-Z0-9_.:/-]*$"))throw new Exception("Unexpected model name.");
 var info=new ProcessStartInfo(exe,"stop "+model){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
 info.EnvironmentVariables["OLLAMA_HOST"]="127.0.0.1:11434";
 info.EnvironmentVariables["NO_COLOR"]="1";
 using(var proc=Process.Start(info)){
 var errors=proc.StandardError.ReadToEndAsync();
 if(!proc.WaitForExit(30000))throw new Exception("Ollama is still busy. Check the tray for status.");
 if(proc.ExitCode!=0)throw new Exception(errors.Result);
 }
 });
 }catch(Exception ex){MessageBox.Show(ex.Message,"Could not unload "+model,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
 finally{stopping=null;Poll();}
 }
 static readonly string userdata=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@".t3\userdata");
 [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
 [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int bytes,out IntPtr statement,IntPtr tail);
 [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr statement);
 [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr statement,int column);
 [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr statement);
 [DllImport("winsqlite3",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
 static string ProviderStatus(){
 IntPtr db=IntPtr.Zero,stmt=IntPtr.Zero;
 try{
 var path=System.Text.Encoding.UTF8.GetBytes(Path.Combine(userdata,"statev2.sqlite")+"\0");
 if(sqlite3_open_v2(path,out db,1,IntPtr.Zero)!=0)return "T3 status unavailable";
 const string sql="SELECT DISTINCT COALESCE(provider_instance_id, provider), provider FROM orchestration_v2_projection_runs WHERE status='running' AND completed_at IS NULL ORDER BY 1";
 if(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero)!=0)return "T3 status unavailable";
 var names=new List<string>();
 Dictionary<string,object> instances=null;
 int result;
 while((result=sqlite3_step(stmt))==100){
 string id=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,0));
 string driver=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,1));
 if(instances==null){
 instances=new Dictionary<string,object>();
 try{
 var settings=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(userdata,"settings.json")));
 instances=(Dictionary<string,object>)settings["providerInstances"];
 }catch{}
 }
 string name=id==driver?(driver=="claudeAgent"?"Claude":driver=="codex"?"Codex":driver=="opencode"?"OpenCode":id):id;
 object entry,label;
 if(instances.TryGetValue(id,out entry) && entry is Dictionary<string,object> && ((Dictionary<string,object>)entry).TryGetValue("displayName",out label) && !String.IsNullOrWhiteSpace(label as string))name=(string)label;
 if(!names.Contains(name))names.Add(name);
 }
 if(result!=101)return "T3 status unavailable";
 return names.Count==0?"T3 idle":"T3 active: "+String.Join(", ",names);
 }catch{return "T3 status unavailable";}
 finally{if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);if(db!=IntPtr.Zero)sqlite3_close(db);}
 }
 static void Poll(){
 int state=0;string names="";
 try{
 var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:11434/api/ps");req.Proxy=null;req.Timeout=2000;req.ReadWriteTimeout=2000;req.AllowAutoRedirect=false;
 using(var resp=req.GetResponse())using(var reader=new StreamReader(resp.GetResponseStream())){
 var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
 foreach(Dictionary<string,object> m in (System.Collections.IEnumerable)data["models"]) names+="\n"+m["name"];
 state=names==""?1:Busy()?3:2;
 }
 }catch{state=0;}
 if(state<2){cpu.Clear();gpu.Clear();}
 current=state;
 var menu=tray.ContextMenuStrip;
 string key=names+"|"+stopping;
 if(key!=shown){
 while(menu.Items.Count>8){var old=menu.Items[2];menu.Items.RemoveAt(2);old.Dispose();}
 int pos=2;
 foreach(string model in names.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
 var item=new ToolStripMenuItem((stopping==model?"Unloading... ":"Unload ")+model);
 item.Enabled=stopping==null;
 item.Click+=delegate{Unload(model);};
 menu.Items.Insert(pos++,item);
 }
 if(pos>2)menu.Items.Insert(pos,new ToolStripSeparator());
 shown=key;
 }
 string text=ProviderStatus()+"\n"+labels[state]+names;
 if(last==text)return;
 tray.Icon=icons[state];tray.Text=text.Length>63?text.Substring(0,60)+"...":text;
 tray.ContextMenuStrip.Items[0].Text=text;
 try{Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,text);}catch{}
 last=text;
 }
 [STAThread] static void Main(){
 bool first;using(var mutex=new Mutex(true,"Local\\GamingPCQwenTray",out first)){
 if(!first)return;
 Application.EnableVisualStyles();
 for(int i=0;i<4;i++)icons[i]=Make(i);
 var menu=new ContextMenuStrip();menu.Font=new Font("Segoe UI",13);
 menu.Items.Add("Checking Ollama");menu.Items.Add(new ToolStripSeparator());
 for(int i=3;i>=0;i--)menu.Items.Add(labels[i],icons[i].ToBitmap());
 menu.Items.Add(new ToolStripSeparator());menu.Items.Add("Exit monitor",null,delegate{Application.Exit();});
 tray.ContextMenuStrip=menu;
 tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)menu.Show(Cursor.Position);};
 Poll();tray.Visible=true;
 var timer=new System.Windows.Forms.Timer();timer.Interval=1200;timer.Tick+=delegate{Poll();};timer.Start();
 try{Application.Run();}finally{tray.Visible=false;tray.Dispose();foreach(var i in icons)i.Dispose();try{File.Delete(file);}catch{}}
 }}
}


