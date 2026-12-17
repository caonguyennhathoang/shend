using System;
using Microsoft.Win32;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly:System.Reflection.AssemblyVersion("0.1.0.0")]
[assembly:System.Reflection.AssemblyProduct("NearDrop")]
class NearDropWindow : Form {
  readonly WebView2 view = new WebView2();
  readonly HttpClient api = new HttpClient();
  readonly JavaScriptSerializer json = new JavaScriptSerializer();
  NotifyIcon tray;Timer notifications;HashSet<string> notified=new HashSet<string>();bool quit;bool notificationsReady;string[] launchPaths=Environment.GetCommandLineArgs();
  Process server; string origin; bool exiting; readonly bool smoke;
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string appID);
  [DllImport("shell32.dll")] static extern int GetCurrentProcessExplicitAppUserModelID(out IntPtr appID);
  [DllImport("shell32.dll",PreserveSig=false)] static extern void SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
  [StructLayout(LayoutKind.Sequential,Pack=4)] struct PropertyKey {public Guid format;public uint id;public PropertyKey(uint value){format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");id=value;}}
  [StructLayout(LayoutKind.Explicit,Size=24)] struct PropVariant {[FieldOffset(0)]public ushort type;[FieldOffset(8)]public IntPtr value;}
  [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPropertyStore {
    [PreserveSig]int GetCount(out uint count);
    [PreserveSig]int GetAt(uint index,out PropertyKey key);
    [PreserveSig]int GetValue(ref PropertyKey key,out PropVariant value);
    [PreserveSig]int SetValue(ref PropertyKey key,ref PropVariant value);
    [PreserveSig]int Commit();
  }
  static void WindowIdentity(IntPtr hwnd){Guid iid=typeof(IPropertyStore).GUID;IPropertyStore store;SHGetPropertyStoreForWindow(hwnd,ref iid,out store);try{
    SetProperty(store,5,"NearDrop.Desktop");
    SetProperty(store,2,"\""+Application.ExecutablePath+"\"");
    SetProperty(store,3,Application.ExecutablePath+",0");
    SetProperty(store,4,"NearDrop");
    Marshal.ThrowExceptionForHR(store.Commit());
  }finally{Marshal.ReleaseComObject(store);}}
  static void SetProperty(IPropertyStore store,uint id,string text){var key=new PropertyKey(id);var value=new PropVariant {type=31,value=Marshal.StringToCoTaskMemUni(text)};try{Marshal.ThrowExceptionForHR(store.SetValue(ref key,ref value));}finally{Marshal.FreeCoTaskMem(value.value);}}
  protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);WindowIdentity(Handle);}
  static System.Threading.Mutex instance;
  [STAThread] static void Main(string[] args) {
    Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID("NearDrop.Desktop"));
    bool first;instance=new System.Threading.Mutex(true,"Local\\NearDropDesktop",out first);if(!first&&Array.IndexOf(args,"--smoke-test")<0){string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NearDrop","inbox");Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,Guid.NewGuid().ToString("N")+".json"),new JavaScriptSerializer().Serialize(args));return;}
    SetProcessDPIAware(); Application.EnableVisualStyles();
    Application.Run(new NearDropWindow(Array.IndexOf(args,"--smoke-test")>=0));
  }
  NearDropWindow(bool testing) {
    smoke=testing;if(smoke){ShowInTaskbar=false;Opacity=0;}
    Text="NearDrop"; Size=new Size(1200,840); MinimumSize=new Size(440,650);
    StartPosition=FormStartPosition.CenterScreen; BackColor=Color.FromArgb(247,249,253);
    Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    view.Dock=DockStyle.Fill; view.DefaultBackgroundColor=BackColor; Controls.Add(view);
    tray=new NotifyIcon {Icon=Icon,Text="NearDrop",Visible=!smoke};var menu=new ContextMenuStrip();menu.Items.Add("Mở NearDrop",null,(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();});menu.Items.Add("Thoát",null,(s,e)=>{quit=true;Close();});tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();};
    view.AllowExternalDrop=true;
    Shown+=Init;
    FormClosing+=(s,e)=>{if(!quit&&!smoke&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
    FormClosing+=(s,e)=>{if(e.Cancel||exiting)return;exiting=true;tray.Dispose();if(notifications!=null)notifications.Stop();try{if(server!=null&&!server.HasExited)server.Kill();}catch{}api.Dispose();};
  }
  async void Init(object sender,EventArgs e) {
    try {
      var info=new ProcessStartInfo(Path.Combine(Application.StartupPath,"runtime","node.exe"),"\""+Path.Combine(Application.StartupPath,"server.cjs")+"\"");
      info.WorkingDirectory=Application.StartupPath;info.UseShellExecute=false;info.CreateNoWindow=true;info.RedirectStandardOutput=true;info.RedirectStandardError=true;info.StandardOutputEncoding=Encoding.UTF8;
      server=Process.Start(info);
      server.ErrorDataReceived+=(s,a)=>{if(a.Data!=null){try{var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NearDrop");Directory.CreateDirectory(folder);File.AppendAllText(Path.Combine(folder,"runtime.log"),a.Data+Environment.NewLine);}catch{}}};server.BeginErrorReadLine();
      var firstLine=server.StandardOutput.ReadLineAsync();
      if(await Task.WhenAny(firstLine,Task.Delay(15000))!=firstLine)throw new Exception("Bộ truyền file chưa khởi động. Hãy mở lại ứng dụng.");
      var boot=json.DeserializeObject(await firstLine) as System.Collections.Generic.Dictionary<string,object>;
      origin="http://127.0.0.1:"+boot["port"];
      api.BaseAddress=new Uri(origin);api.DefaultRequestHeaders.Add("X-NearDrop-Key",(string)boot["key"]);
      var storage=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NearDrop","WebView");
      var environment=await CoreWebView2Environment.CreateAsync(null,storage);
      await view.EnsureCoreWebView2Async(environment);
      var core=view.CoreWebView2;core.Settings.IsStatusBarEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;
      core.NavigationStarting+=(s,a)=>{Uri target; a.Cancel=!Uri.TryCreate(a.Uri,UriKind.Absolute,out target)||target.GetLeftPart(UriPartial.Authority)!=origin;};
      VisibleChanged+=async(s,a)=>{try{if(Visible)core.Resume();else await core.TrySuspendAsync();}catch{}};
      core.NewWindowRequested+=(s,a)=>a.Handled=true;
      core.PermissionRequested+=(s,a)=>a.State=CoreWebView2PermissionState.Deny;
      core.WebMessageReceived+=Message;
      await core.AddScriptToExecuteOnDocumentCreatedAsync(@"
        document.addEventListener('dragover', function(e) {
          if (Array.from(e.dataTransfer.types).includes('Files')) {e.preventDefault(); e.dataTransfer.dropEffect='copy';}
        });
        document.addEventListener('drop', function(e) {
          if (!Array.from(e.dataTransfer.types).includes('Files')) return;
          e.preventDefault();
          chrome.webview.postMessageWithAdditionalObjects('dropFiles', e.dataTransfer.files);
        });
      ");
      notifications=new Timer {Interval=2000};notifications.Tick+=async(s,a)=>{try{string inbox=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NearDrop","inbox");if(Directory.Exists(inbox))foreach(string request in Directory.GetFiles(inbox,"*.json")){string[] items=json.Deserialize<string[]>(File.ReadAllText(request));File.Delete(request);Show();WindowState=FormWindowState.Normal;Activate();await SelectPaths(items);}var state=json.DeserializeObject(await api.GetStringAsync("/api/state")) as Dictionary<string,object>;foreach(var item in (object[])state["transfers"]){var t=item as Dictionary<string,object>;if(notificationsReady&&t["direction"].ToString()=="in"&&(t["status"].ToString()=="waiting"||t["status"].ToString()=="completed")&&notified.Add(t["id"].ToString()+t["status"].ToString())){tray.BalloonTipTitle="NearDrop";tray.BalloonTipText=t["status"].ToString()=="waiting"?"Yêu cầu nhận file từ "+t["deviceName"]:"Đã nhận file từ "+t["deviceName"];tray.ShowBalloonTip(4000);}}if(!notificationsReady){foreach(var item in (object[])state["transfers"]){var t=item as Dictionary<string,object>;notified.Add(t["id"].ToString()+t["status"].ToString());}notificationsReady=true;}}catch{}};if(!smoke)notifications.Start();
      foreach(var arg in launchPaths){if(File.Exists(arg)&&!arg.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))await SelectPaths(new[]{arg});}
      if(Array.IndexOf(launchPaths,"--hidden")>=0)Hide();
      core.Navigate(origin+"/#key="+boot["key"]);
      if(smoke){
        IntPtr appID;Marshal.ThrowExceptionForHR(GetCurrentProcessExplicitAppUserModelID(out appID));
        try{if(Marshal.PtrToStringUni(appID)!="NearDrop.Desktop")throw new Exception("Taskbar application identity mismatch");}finally{Marshal.FreeCoTaskMem(appID);}
        bool ready=false;
        for(int i=0;i<100;i++){await Task.Delay(150);if(await core.ExecuteScriptAsync("document.querySelector('#selfName') && document.querySelector('#selfName').textContent !== 'Đang khởi động…'")=="true"){ready=true;break;}}
        if(!ready)throw new Exception("UI failed to load backend state");
        var fixture=Path.Combine(Path.GetTempPath(),"NearDrop-drop-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixture);
        var dropFile=Path.Combine(fixture,"kéo thả.txt");File.WriteAllText(dropFile,"NearDrop drag and drop smoke test");
        var dropFolder=Path.Combine(fixture,"thư mục");Directory.CreateDirectory(dropFolder);File.WriteAllText(Path.Combine(dropFolder,"inside.txt"),"folder test");
        var selectedIds=new List<string>();
        try {
          foreach(var type in new[]{"dragEnter","dragOver","drop"})await core.CallDevToolsProtocolMethodAsync("Input.dispatchDragEvent",json.Serialize(new {type=type,x=400,y=250,data=new {items=new object[0],files=new[]{dropFile,dropFolder},dragOperationsMask=1}}));
          bool dropped=false;
          for(int i=0;i<60;i++){await Task.Delay(150);var snapshot=json.DeserializeObject(await api.GetStringAsync("/api/state")) as Dictionary<string,object>;bool fileFound=false,folderFound=false;foreach(var item in (object[])snapshot["selected"]){var f=item as Dictionary<string,object>;if(f["name"].ToString()=="kéo thả.txt"){fileFound=true;if(!selectedIds.Contains(f["id"].ToString()))selectedIds.Add(f["id"].ToString());}if(f["name"].ToString()=="thư mục.zip"){folderFound=true;if(!selectedIds.Contains(f["id"].ToString()))selectedIds.Add(f["id"].ToString());}}if(fileFound&&folderFound){dropped=true;break;}}
          if(!dropped)throw new Exception("WebView file/folder drag-drop bridge failed");
        }finally{foreach(var id in selectedIds)api.PostAsync("/api/remove",new StringContent(json.Serialize(new {id=id}),Encoding.UTF8,"application/json")).GetAwaiter().GetResult();Directory.Delete(fixture,true);}
        await core.ExecuteScriptAsync("document.querySelector('[data-tab=settings]').click()");
        if(await core.ExecuteScriptAsync("!document.querySelector('#settingsView').hidden")=="true")File.WriteAllText(Path.Combine(Application.StartupPath,"smoke-result.txt"),"PASS: native WebView2 loaded; local backend connected; real file and folder drop reached backend; settings navigation worked.");
        else throw new Exception("Settings navigation failed");
        Close();
      }
    } catch(Exception ex) {if(smoke){Environment.ExitCode=1;File.WriteAllText(Path.Combine(Application.StartupPath,"smoke-result.txt"),ex.ToString());}else MessageBox.Show(this,"Không mở được NearDrop. "+ex.Message+"\nỨng dụng cần Microsoft Edge WebView2 Runtime.","NearDrop");Close();}
  }
  async void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
    if(!e.Source.StartsWith(origin+"/",StringComparison.Ordinal))return;
    try {
      string command=e.TryGetWebMessageAsString();
      if(command=="dropFiles") {
        var paths=new List<string>();foreach(var item in e.AdditionalObjects){var file=item as CoreWebView2File;if(file!=null&&!String.IsNullOrEmpty(file.Path))paths.Add(file.Path);}
        if(paths.Count==0)throw new Exception("Không đọc được file vừa thả. Hãy kéo file từ File Explorer.");
        await SelectPaths(paths.ToArray());
        await view.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-tab=send]').click();document.querySelector('.file-tray').scrollIntoView({block:'nearest'});");
        return;
      }
      if(command.StartsWith("openHistory|")){var parts=command.Split('|');var response=await api.PostAsync("/api/history-file",new StringContent(json.Serialize(new {id=parts[1]}),Encoding.UTF8,"application/json"));if(!response.IsSuccessStatusCode)throw new Exception("File không còn ở nơi đã lưu");var item=json.DeserializeObject(await response.Content.ReadAsStringAsync()) as Dictionary<string,object>;var file=(string)item["path"];if(parts.Length>2&&parts[2]=="folder")Process.Start("explorer.exe","/select,\""+file+"\"");else Process.Start(new ProcessStartInfo(file){UseShellExecute=true});return;}
      if(command=="pickFolder"||command=="destination"){using(var picker=new FolderBrowserDialog()){picker.Description=command=="pickFolder"?"Chọn thư mục gửi dưới dạng ZIP":"Chọn thư mục nhận";if(picker.ShowDialog(this)==DialogResult.OK){var route=command=="pickFolder"?"/api/folder":"/api/settings";object data=command=="pickFolder"?(object)new {path=picker.SelectedPath}:new {downloadDir=picker.SelectedPath};var response=await api.PostAsync(route,new StringContent(json.Serialize(data),Encoding.UTF8,"application/json"));if(!response.IsSuccessStatusCode)await Error("Không xử lý được thư mục");}}return;}
      if(command=="autostart"){using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){if(key.GetValue("NearDrop")==null){key.SetValue("NearDrop","\""+Application.ExecutablePath+"\" --hidden");await Error("Đã bật khởi động cùng Windows");}else{key.DeleteValue("NearDrop",false);await Error("Đã tắt khởi động cùng Windows");}}return;}
      if(command=="contextMenu"){var keyPath=@"Software\Classes\*\shell\NearDrop";using(var key=Registry.CurrentUser.CreateSubKey(keyPath)){key.SetValue("","Gửi bằng NearDrop");using(var cmd=key.CreateSubKey("command"))cmd.SetValue("","\""+Application.ExecutablePath+"\" \"%1\"");}await Error("Đã thêm Gửi bằng NearDrop vào menu chuột phải");return;}
      if(command=="pickFiles") {
        using(var picker=new OpenFileDialog {Title="Chọn file để gửi",Multiselect=true,CheckFileExists=true}){
          if(picker.ShowDialog(this)!=DialogResult.OK)return;
          var response=await api.PostAsync("/api/select",new StringContent(json.Serialize(new {paths=picker.FileNames}),Encoding.UTF8,"application/json"));
          if(!response.IsSuccessStatusCode)await Error("Không chọn được file. Hãy kiểm tra quyền đọc file.");
        }
      } else if(command=="openFolder") {
        var text=await api.GetStringAsync("/api/state");
        var state=json.DeserializeObject(text) as System.Collections.Generic.Dictionary<string,object>;
        var self=state["self"] as System.Collections.Generic.Dictionary<string,object>;
        var folder=(string)self["downloadDir"];Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe","\""+folder+"\""){UseShellExecute=true});
      }
    } catch(Exception ex) {var ignored=Error(ex.Message);}
  }
  async Task SelectPaths(string[] paths){var files=new List<string>();foreach(var p in paths){if(Directory.Exists(p)){var res=await api.PostAsync("/api/folder",new StringContent(json.Serialize(new {path=p}),Encoding.UTF8,"application/json"));res.EnsureSuccessStatusCode();}else if(File.Exists(p))files.Add(p);}if(files.Count>0){var res=await api.PostAsync("/api/select",new StringContent(json.Serialize(new {paths=files}),Encoding.UTF8,"application/json"));res.EnsureSuccessStatusCode();}}
  Task Error(string message) {return view.CoreWebView2.ExecuteScriptAsync("window.nearDropError("+json.Serialize(message)+")");}
}
