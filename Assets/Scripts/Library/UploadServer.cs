using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace VrPlayer
{
    /// A tiny HTTP server so a browser on the same network can send video files to the phone.
    /// GET / serves the upload page; each file is sent as the raw body of POST /upload?name=...
    /// Everything needs the access key from the URL, because anyone on the Wi-Fi could reach the port.
    public sealed class UploadServer
    {
        TcpListener _listener;
        volatile bool _running;
        string _key;

        /// Where uploads are written. Set from the main thread whenever the chosen folder changes.
        public volatile string TargetFolder;
        public int Port { get; private set; }
        public bool Running => _running;
        /// Full paths of files that finished uploading, for the main thread to pick up.
        public readonly ConcurrentQueue<string> Received = new ConcurrentQueue<string>();

        public bool Start(int port, string key)
        {
            Stop();
            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
            }
            catch (Exception e)
            {
                Debug.LogWarning("VrPlayer upload server cannot listen on " + port + ": " + e.Message);
                return false;
            }
            Port = port; _key = key; _running = true;
            var listener = _listener;
            Task.Run(() => AcceptLoop(listener));
            Debug.Log("VrPlayer upload server listening on " + port);
            return true;
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch (Exception) { }
            _listener = null;
        }

        async Task AcceptLoop(TcpListener listener)
        {
            while (_running)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(); }
                catch (Exception) { break; }
                _ = Task.Run(() => Handle(client));
            }
        }

        // ---------- One request ----------

        void Handle(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 60000; client.SendTimeout = 60000;
                    var stream = client.GetStream();
                    var buffer = new byte[64 * 1024];
                    int have = 0, headerEnd = -1;
                    while (headerEnd < 0)
                    {
                        if (have == buffer.Length) { Reply(stream, 431, "Header too large"); return; }
                        int n = stream.Read(buffer, have, buffer.Length - have);
                        if (n <= 0) return;
                        have += n;
                        headerEnd = IndexOf(buffer, have, new byte[] { 13, 10, 13, 10 });
                    }
                    var head = Encoding.ASCII.GetString(buffer, 0, headerEnd).Split(new[] { "\r\n" }, StringSplitOptions.None);
                    var parts = head[0].Split(' ');
                    if (parts.Length < 2) { Reply(stream, 400, "Bad request"); return; }
                    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 1; i < head.Length; i++)
                    {
                        int colon = head[i].IndexOf(':');
                        if (colon > 0) headers[head[i].Substring(0, colon).Trim()] = head[i].Substring(colon + 1).Trim();
                    }
                    var target = parts[1];
                    var path = target; var query = "";
                    int q = target.IndexOf('?');
                    if (q >= 0) { path = target.Substring(0, q); query = target.Substring(q + 1); }
                    var args = ParseQuery(query);
                    bool authorised = args.TryGetValue("k", out var k) && k == _key;

                    if (parts[0] == "GET" && path == "/") { Reply(stream, 200, Page.Html, "text/html; charset=utf-8"); return; }
                    if (!authorised) { Reply(stream, 403, "Wrong or missing access key. Open the link shown on the phone."); return; }
                    if (parts[0] == "GET" && path == "/info")
                    {
                        var folder = TargetFolder;
                        Reply(stream, 200, folder == null ? "{\"folder\":null}"
                            : "{\"folder\":\"" + Json(Path.GetFileName(folder.TrimEnd('/'))) + "\"}", "application/json");
                        return;
                    }
                    if (parts[0] == "POST" && path == "/upload")
                    {
                        Upload(stream, args, headers, buffer, headerEnd + 4, have);
                        return;
                    }
                    if (parts[0] == "POST" && path == "/chunk")
                    {
                        Chunk(stream, args, headers, buffer, headerEnd + 4, have);
                        return;
                    }
                    if (parts[0] == "POST" && path == "/cancel")
                    {
                        Cancel(stream, args);
                        return;
                    }
                    Reply(stream, 404, "Not found");
                }
                catch (Exception e) { Debug.Log("VrPlayer upload connection ended: " + e.Message); }
            }
        }

        void Upload(NetworkStream stream, Dictionary<string, string> args, Dictionary<string, string> headers,
            byte[] buffer, int bodyStart, int have)
        {
            var folder = TargetFolder;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            { Reply(stream, 409, "No upload folder is chosen on the phone. Add a directory in the app first."); return; }
            if (!headers.TryGetValue("Content-Length", out var lengthText) || !long.TryParse(lengthText, out long length) || length < 0)
            { Reply(stream, 411, "Content-Length required"); return; }

            args.TryGetValue("name", out var rawName);
            var name = Clean(rawName);
            if (name == null) { Reply(stream, 400, "Bad file name"); return; }
            if (!FileBrowser.IsVideo(name)) { Reply(stream, 415, "Only video files can be uploaded (mp4, mkv, mov, webm, ts, m4v)."); return; }

            var final = FileBrowser.UniquePath(folder, name);
            var part = Path.Combine(folder, "." + Path.GetFileName(final) + ".part");   // hidden until complete
            try
            {
                using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 256 * 1024))
                {
                    long left = length;
                    int fromHeader = (int)Math.Min(have - bodyStart, left);
                    file.Write(buffer, bodyStart, fromHeader);
                    left -= fromHeader;
                    while (left > 0)
                    {
                        int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                        if (n <= 0) throw new IOException("Connection closed before the whole file arrived");
                        file.Write(buffer, 0, n);
                        left -= n;
                    }
                }
                File.Move(part, final);
            }
            catch (Exception e)
            {
                try { File.Delete(part); } catch (Exception) { }
                Debug.LogWarning("VrPlayer upload failed: " + e.Message);
                try { Reply(stream, 500, "Upload failed: " + e.Message); } catch (Exception) { }
                return;
            }
            Debug.Log("VrPlayer received " + final);
            Received.Enqueue(final);
            Reply(stream, 200, "{\"saved\":\"" + Json(Path.GetFileName(final)) + "\"}", "application/json");
        }

        // Files arrive in pieces so the page can pause, resume and cancel. Each piece says where it starts; the
        // partial file (hidden, named after the upload id) is cut back to that point first, so a piece that was
        // interrupted half way can simply be sent again.
        readonly ConcurrentDictionary<string, string> _partFolders = new ConcurrentDictionary<string, string>();

        static bool ValidId(string id)
        {
            if (id == null || id.Length < 8 || id.Length > 40) return false;
            foreach (var c in id) if (!char.IsLetterOrDigit(c) || c > 127) return false;
            return true;
        }

        void Chunk(NetworkStream stream, Dictionary<string, string> args, Dictionary<string, string> headers,
            byte[] buffer, int bodyStart, int have)
        {
            args.TryGetValue("id", out var id);
            args.TryGetValue("name", out var rawName);
            args.TryGetValue("offset", out var offsetText);
            args.TryGetValue("total", out var totalText);
            if (!ValidId(id) || !long.TryParse(offsetText, out long offset) || !long.TryParse(totalText, out long total) || offset < 0 || total < 0)
            { Reply(stream, 400, "Bad request"); return; }
            if (!headers.TryGetValue("Content-Length", out var lengthText) || !long.TryParse(lengthText, out long length) || length < 0)
            { Reply(stream, 411, "Content-Length required"); return; }
            var name = Clean(rawName);
            if (name == null) { Reply(stream, 400, "Bad file name"); return; }
            if (!FileBrowser.IsVideo(name)) { Reply(stream, 415, "Only video files can be uploaded (mp4, mkv, mov, webm, ts, m4v)."); return; }

            string folder;
            if (offset == 0)
            {
                folder = TargetFolder;
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                { Reply(stream, 409, "No upload folder is chosen on the phone. Add a directory in the app first."); return; }
                _partFolders[id] = folder;
                RemoveStaleParts(folder);
            }
            else if (!_partFolders.TryGetValue(id, out folder)) { Reply(stream, 409, "{\"have\":0}"); return; }

            var part = Path.Combine(folder, "." + id + ".part");
            long existing = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (offset > existing) { Reply(stream, 409, "{\"have\":" + existing + "}", "application/json"); return; }
            try
            {
                using (var file = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 256 * 1024))
                {
                    file.SetLength(offset);
                    file.Position = offset;
                    long left = length;
                    int fromHeader = (int)Math.Min(have - bodyStart, left);
                    file.Write(buffer, bodyStart, fromHeader);
                    left -= fromHeader;
                    while (left > 0)
                    {
                        int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                        if (n <= 0) throw new IOException("Connection closed in the middle of a piece");
                        file.Write(buffer, 0, n);
                        left -= n;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.Log("VrPlayer upload piece interrupted: " + e.Message);   // the part file stays so the page can resume
                try { Reply(stream, 500, "Upload failed: " + e.Message); } catch (Exception) { }
                return;
            }

            long now = offset + length;
            if (now < total) { Reply(stream, 200, "{\"have\":" + now + ",\"done\":false}", "application/json"); return; }
            try
            {
                var final = FileBrowser.UniquePath(folder, name);
                File.Move(part, final);
                _partFolders.TryRemove(id, out _);
                Debug.Log("VrPlayer received " + final);
                Received.Enqueue(final);
                Reply(stream, 200, "{\"have\":" + now + ",\"done\":true,\"saved\":\"" + Json(Path.GetFileName(final)) + "\"}", "application/json");
            }
            catch (Exception e) { Reply(stream, 500, "Could not save the file: " + e.Message); }
        }

        void Cancel(NetworkStream stream, Dictionary<string, string> args)
        {
            args.TryGetValue("id", out var id);
            if (ValidId(id) && _partFolders.TryRemove(id, out var folder))
                try { File.Delete(Path.Combine(folder, "." + id + ".part")); } catch (Exception) { }
            Reply(stream, 200, "{}", "application/json");
        }

        /// Pieces of uploads abandoned more than a day ago.
        static void RemoveStaleParts(string folder)
        {
            try
            {
                foreach (var file in Directory.GetFiles(folder, ".*.part"))
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(1)) File.Delete(file);
            }
            catch (Exception) { }
        }

        // ---------- Helpers ----------

        static string Clean(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var name = Path.GetFileName(raw.Replace('\\', '/'));
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().TrimStart('.');
            return name.Length == 0 ? null : name;
        }

        static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>();
            foreach (var pair in query.Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                var key = eq < 0 ? pair : pair.Substring(0, eq);
                var value = eq < 0 ? "" : pair.Substring(eq + 1);
                result[Uri.UnescapeDataString(key)] = Uri.UnescapeDataString(value.Replace('+', ' '));
            }
            return result;
        }

        static string Json(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        static int IndexOf(byte[] data, int length, byte[] pattern)
        {
            for (int i = 0; i + pattern.Length <= length; i++)
            {
                int j = 0;
                while (j < pattern.Length && data[i + j] == pattern[j]) j++;
                if (j == pattern.Length) return i;
            }
            return -1;
        }

        static void Reply(NetworkStream stream, int status, string body, string type = "text/plain; charset=utf-8")
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            var head = "HTTP/1.1 " + status + " " + (status == 200 ? "OK" : "Error") + "\r\nContent-Type: " + type +
                       "\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n";
            var headBytes = Encoding.ASCII.GetBytes(head);
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }

        // ---------- The phone's own address ----------

        /// The phone's IPv4 address on the local network (Wi-Fi preferred), or null.
        public static string LocalAddress()
        {
            if (Application.platform == RuntimePlatform.Android)
            {
                try
                {
                    string best = null;
                    using var interfaces = new AndroidJavaClass("java.net.NetworkInterface");
                    using var list = interfaces.CallStatic<AndroidJavaObject>("getNetworkInterfaces");
                    while (list != null && list.Call<bool>("hasMoreElements"))
                    {
                        using var nic = list.Call<AndroidJavaObject>("nextElement");
                        if (!nic.Call<bool>("isUp") || nic.Call<bool>("isLoopback")) continue;
                        var name = nic.Call<string>("getName");
                        using var addresses = nic.Call<AndroidJavaObject>("getInetAddresses");
                        while (addresses.Call<bool>("hasMoreElements"))
                        {
                            using var address = addresses.Call<AndroidJavaObject>("nextElement");
                            var text = address.Call<string>("getHostAddress");
                            if (text.Contains(":")) continue;   // IPv6
                            if (name.StartsWith("wlan")) return text;
                            if (best == null) best = text;
                        }
                    }
                    return best;
                }
                catch (Exception e) { Debug.LogWarning("Cannot read the phone's address: " + e.Message); }
            }
            try
            {
                foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
                            return a.Address.ToString();
                }
            }
            catch (Exception) { }
            return null;
        }

        public static string NewKey()
        {
            const string letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";   // no look-alikes
            var random = new System.Random();
            var key = new char[6];
            for (int i = 0; i < key.Length; i++) key[i] = letters[random.Next(letters.Length)];
            return new string(key);
        }

        static class Page
        {
            public const string Html = @"<!DOCTYPE html>
<html lang=""en""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>Upload to VR Player</title>
<style>
:root{color-scheme:light dark;--bg:#f1f1f6;--card:#fff;--text:#111;--sub:#6b6b78;--accent:#007aff;--line:#d6d6de;--good:#2a9d4a;--bad:#d93025}
@media(prefers-color-scheme:dark){:root{--bg:#0e0e12;--card:#1d1d24;--text:#f5f5f8;--sub:#9a9eb0;--accent:#459bff;--line:#2e2e38;--good:#4dd070;--bad:#ff6b5e}}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:16px -apple-system,Segoe UI,Roboto,sans-serif}
main{max-width:640px;margin:0 auto;padding:24px 16px}
h1{font-size:28px;margin:8px 0 4px}p.sub{color:var(--sub);margin:0 0 20px}
#drop{background:var(--card);border:2px dashed var(--line);border-radius:20px;padding:40px 16px;text-align:center;cursor:pointer}
#drop.over{border-color:var(--accent)}#drop b{display:block;font-size:20px;margin-bottom:6px}
button{margin-top:14px;background:var(--accent);color:#fff;border:0;border-radius:12px;padding:12px 22px;font-size:16px;cursor:pointer}
#sum{margin-top:20px;position:sticky;top:8px;z-index:1;box-shadow:0 2px 10px rgba(0,0,0,.15)}
#list{margin-top:12px;display:grid;gap:10px}
.file{background:var(--card);border-radius:14px;padding:12px 14px}
.file .row{display:flex;justify-content:space-between;gap:12px}.file .name{overflow-wrap:anywhere}.file .st{color:var(--sub);text-align:right}
.bar{height:6px;background:var(--line);border-radius:3px;margin-top:8px;overflow:hidden}.bar i{display:block;height:100%;width:0;background:var(--accent)}
.acts button{margin:10px 8px 0 0;padding:6px 14px;font-size:14px;background:var(--line);color:var(--text)}.acts .cx{color:var(--bad)}
.ok .st{color:var(--good)}.ok .bar i{background:var(--good)}.err .st{color:var(--bad)}.err .bar i{background:var(--bad)}
#msg{margin:0 0 16px;color:var(--bad)}
</style></head><body><main>
<h1>Upload to VR Player</h1>
<p class=""sub"" id=""dest"">Checking the phone...</p>
<p id=""msg""></p>
<div id=""drop""><b>Drop videos here</b>or click to choose files (you can pick several)<br>
<button type=""button"">Choose files</button></div>
<input id=""pick"" type=""file"" multiple accept="".mp4,.mkv,.mov,.webm,.ts,.m4v,video/*"" hidden>
<div id=""sum"" class=""file"" hidden><div id=""total""></div><div class=""bar""><i></i></div></div>
<div id=""list""></div>
</main>
<script>
const key=new URLSearchParams(location.search).get('k')||'';
const K=encodeURIComponent(key);
const dest=document.getElementById('dest'),msg=document.getElementById('msg'),list=document.getElementById('list');
const drop=document.getElementById('drop'),pick=document.getElementById('pick');
let ready=false;
fetch('/info?k='+K).then(r=>{if(!r.ok)throw new Error(r.status==403?'Open the full link shown on the phone (it includes the access key).':'The phone did not answer.');return r.json()})
.then(j=>{if(j.folder){ready=true;dest.textContent='Files go to the folder: '+j.folder}else{dest.textContent='';msg.textContent='Add a directory in the app first, then reload this page.'}})
.catch(e=>{dest.textContent='';msg.textContent=e.message});
const size=n=>n>1e9?(n/1e9).toFixed(2)+' GB':(n/1e6).toFixed(1)+' MB';
const rate=b=>size(b)+'/s';
const clock=t=>{if(!isFinite(t)||t<0)return '...';t=Math.round(t);const h=Math.floor(t/3600),m=Math.floor(t%3600/60),s=t%60,p=n=>String(n).padStart(2,'0');return h?h+':'+p(m)+':'+p(s):m+':'+p(s)};
const CH=8*1024*1024;
const items=[];let busy=false,speed=0,lastT=0,lastL=0;
const uid=()=>Math.random().toString(36).slice(2,10)+Date.now().toString(36);
function add(files){
if(!items.some(i=>i.state=='wait'||i.state=='run'))speed=0;
for(const f of files){const el=document.createElement('div');el.className='file';
el.innerHTML='<div class=""row""><span class=""name""></span><span class=""st"">waiting</span></div><div class=""bar""><i></i></div><div class=""acts""><button class=""pp"">Pause</button><button class=""cx"">Cancel</button></div>';
el.querySelector('.name').textContent=f.name+'  ('+size(f.size)+')';list.prepend(el);
const it={id:uid(),f,el,offset:0,loaded:0,state:'wait',xhr:null,tries:0,note:''};items.push(it);
el.querySelector('.pp').onclick=()=>it.state=='paused'?resume(it):pause(it);
el.querySelector('.cx').onclick=()=>cancel(it)}
refresh();pump()}
function pump(){if(busy)return;const it=items.find(i=>i.state=='wait');if(!it)return;
if(!ready){it.state='fail';fail(it,'not ready');refresh();return pump()}
busy=true;it.state='run';lastT=performance.now();lastL=it.offset;send(it)}
function send(it){
const start=it.offset,end=Math.min(start+CH,it.f.size);
const x=new XMLHttpRequest();it.xhr=x;
x.open('POST','/chunk?k='+K+'&id='+it.id+'&name='+encodeURIComponent(it.f.name)+'&offset='+start+'&total='+it.f.size);
x.upload.onprogress=e=>{if(it.xhr!==x||!e.lengthComputable)return;it.loaded=start+e.loaded;const now=performance.now(),dt=(now-lastT)/1000;
if(dt>=0.5){const inst=(it.loaded-lastL)/dt;speed=speed>0?speed*0.7+inst*0.3:inst;lastT=now;lastL=it.loaded}refresh()};
x.onload=()=>{if(it.xhr!==x)return;it.xhr=null;
if(x.status==200){it.offset=end;it.loaded=end;it.tries=0;if(end>=it.f.size)finish(it);else send(it)}
else if(x.status==409&&it.tries++<3){let h=0;try{h=JSON.parse(x.responseText).have}catch(e){}it.offset=h;it.loaded=h;lastL=h;send(it)}
else{it.state='fail';fail(it,x.responseText||('error '+x.status));busy=false;refresh();pump()}};
x.onerror=()=>{if(it.xhr!==x)return;it.xhr=null;it.state='paused';it.note='connection lost';busy=false;refresh();pump()};
x.send(it.f.slice(start,end))}
function finish(it){it.state='done';it.loaded=it.f.size;it.el.classList.add('ok');busy=false;refresh();pump()}
function stop(it){const x=it.xhr;it.xhr=null;if(x)x.abort()}
function pause(it){if(it.state=='run'){stop(it);it.loaded=it.offset;busy=false}else if(it.state!='wait')return;it.state='paused';it.note='';refresh();pump()}
function resume(it){if(it.state!='paused')return;it.state='wait';it.note='';refresh();pump()}
function cancel(it){if(it.state=='done'||it.state=='fail'||it.state=='cancelled')return;
const was=it.state;stop(it);it.state='cancelled';if(was=='run')busy=false;
fetch('/cancel?k='+K+'&id='+it.id,{method:'POST'}).catch(()=>{});
it.el.classList.add('err');refresh();pump()}
function fail(it,t){it.el.classList.add('err');it.el.querySelector('.st').textContent='failed';const m=document.createElement('div');m.style.color='var(--sub)';m.style.marginTop='6px';m.textContent=t;it.el.appendChild(m)}
function refresh(){
let ahead=0,all=0,sent=0,fin=0,active=0,paused=0;
for(const it of items){
const st=it.el.querySelector('.st'),pct=Math.round(it.loaded/it.f.size*100)||0;
it.el.querySelector('i').style.width=(it.state=='done'?100:it.loaded/it.f.size*100)+'%';
it.el.querySelector('.acts').hidden=it.state=='done'||it.state=='fail'||it.state=='cancelled';
it.el.querySelector('.pp').textContent=it.state=='paused'?'Resume':'Pause';
if(it.state=='cancelled'){st.textContent='cancelled';continue}
if(it.state=='fail')continue;
all+=it.f.size;sent+=it.state=='done'?it.f.size:it.loaded;
if(it.state=='done'){fin++;st.textContent='done';continue}
if(it.state=='paused'){paused++;st.textContent='paused at '+pct+'%'+(it.note?' - '+it.note:'');continue}
active++;ahead+=it.f.size-it.loaded;
const t=speed>0?ahead/speed:NaN;
if(it.state=='run')st.textContent=pct+'% - '+(speed>0?rate(speed)+' - ':'')+clock(t)+' left';
else st.textContent='waiting - '+(isFinite(t)?clock(t)+' left':'...')}
const sum=document.getElementById('sum');
if(!all){sum.hidden=true;return}
sum.hidden=false;
sum.querySelector('i').style.width=(sent/all*100)+'%';
const extra=paused?' ('+paused+' paused)':'';
document.getElementById('total').textContent=active?fin+' of '+(fin+active+paused)+' files done - '+size(ahead)+' left - '+(speed>0?rate(speed)+' - about '+clock(ahead/speed)+' left':'estimating...')+extra
:paused?paused+' file'+(paused==1?'':'s')+' paused - press Resume to continue':'All done: '+fin+' file'+(fin==1?'':'s')+' uploaded'}
setInterval(refresh,1000);
drop.onclick=()=>pick.click();pick.onchange=()=>{add(pick.files);pick.value=''};
drop.ondragover=e=>{e.preventDefault();drop.classList.add('over')};drop.ondragleave=()=>drop.classList.remove('over');
drop.ondrop=e=>{e.preventDefault();drop.classList.remove('over');add(e.dataTransfer.files)};
</script></body></html>";
        }
    }
}
