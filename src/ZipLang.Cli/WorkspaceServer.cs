using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

static class WorkspaceServer
{
    private static readonly string Root = Path.Combine(Environment.CurrentDirectory, "ziplang-workspace");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task RunAsync(string[] args)
    {
        var port = 4783;
        var portArg = Array.IndexOf(args, "--port");
        if (portArg >= 0 && portArg + 1 < args.Length && int.TryParse(args[portArg + 1], out var parsed))
            port = parsed;
        Directory.CreateDirectory(Root);
        var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();
        Console.WriteLine("ZipLang Workspace is running:");
        Console.WriteLine($"  {prefix}");
        Console.WriteLine("  Project folder: " + Root);
        Console.WriteLine("  Press Ctrl+C to stop.");
        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                _ = Task.Run(() => HandleAsync(context));
            }
        }
        catch (HttpListenerException) { }
        finally { listener.Close(); }
    }

    private static async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var request = context.Request;
            var response = context.Response;
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Cache-Control"] = "no-store";
            if (request.HttpMethod == "OPTIONS")
            {
                response.Headers["Access-Control-Allow-Origin"] = "http://127.0.0.1";
                response.Headers["Access-Control-Allow-Methods"] = "GET,POST,PUT,OPTIONS";
                response.Headers["Access-Control-Allow-Headers"] = "Content-Type";
                response.StatusCode = 204;
                response.Close();
                return;
            }

            if (request.Url?.AbsolutePath == "/" && request.HttpMethod == "GET")
            {
                await WriteAsync(response, 200, "text/html; charset=utf-8", WorkspaceHtml);
                return;
            }

            if (request.Url?.AbsolutePath == "/api/ai/status" && request.HttpMethod == "GET")
            {
                await JsonAsync(response, 200, WorkspaceAi.GetStatus());
                return;
            }

            if (request.Url?.AbsolutePath == "/api/ai/chat" && request.HttpMethod == "POST")
            {
                var body = await JsonSerializer.DeserializeAsync<AiChatRequest>(request.InputStream, JsonOptions);
                if (body is null || string.IsNullOrWhiteSpace(body.Message))
                {
                    await JsonAsync(response, 400, new { error = "Message is required." });
                    return;
                }
                var answer = await WorkspaceAi.AskAsync(body.Message, body.FilePath, body.FileContent);
                await JsonAsync(response, 200, new { answer });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/community" && request.HttpMethod == "GET")
            {
                var projects = await CommunityService.GetProjectsAsync();
                await JsonAsync(response, 200, new { projects, submitUrl = CommunityService.SubmitUrl, languages = CommunityService.Languages, pythonLanguageSharePercent = CommunityService.PythonLanguageSharePercent });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/files" && request.HttpMethod == "GET")
            {
                var files = Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
                    .Select(p => new { path = Path.GetRelativePath(Root, p).Replace('\\', '/'), size = new FileInfo(p).Length })
                    .OrderBy(x => x.path, StringComparer.OrdinalIgnoreCase).ToArray();
                await JsonAsync(response, 200, new { root = Root, files });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/file" && request.HttpMethod == "GET")
            {
                var path = SafePath(request.QueryString["path"]);
                if (!File.Exists(path)) { await JsonAsync(response, 404, new { error = "File not found." }); return; }
                var info = new FileInfo(path);
                if (info.Length > 2 * 1024 * 1024) { await JsonAsync(response, 413, new { error = "Editor limit is 2 MB per file." }); return; }
                var content = await File.ReadAllTextAsync(path, Encoding.UTF8);
                await JsonAsync(response, 200, new { path = Path.GetRelativePath(Root, path).Replace('\\', '/'), content });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/file" && request.HttpMethod == "PUT")
            {
                var body = await JsonSerializer.DeserializeAsync<SaveRequest>(request.InputStream, JsonOptions);
                if (body is null || string.IsNullOrWhiteSpace(body.Path)) { await JsonAsync(response, 400, new { error = "Path is required." }); return; }
                if (body.Content.Length > 2 * 1024 * 1024) { await JsonAsync(response, 413, new { error = "File exceeds 2 MB." }); return; }
                var path = SafePath(body.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, body.Content, new UTF8Encoding(false));
                await JsonAsync(response, 200, new { saved = true, path = body.Path });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/import" && request.HttpMethod == "POST")
            {
                var body = await JsonSerializer.DeserializeAsync<ImportRequest>(request.InputStream, JsonOptions);
                if (body is null || string.IsNullOrWhiteSpace(body.Url)) { await JsonAsync(response, 400, new { error = "GitHub URL is required." }); return; }
                if (Directory.EnumerateFileSystemEntries(Root).Any())
                {
                    await JsonAsync(response, 409, new { error = "Workspace is not empty. Export or move the current project before importing another." });
                    return;
                }
                await GitHubImporter.ImportAsync(body.Url, Root);
                await JsonAsync(response, 200, new { imported = true, root = Root });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/export" && request.HttpMethod == "POST")
            {
                var name = "ZipLang-Project.zip";
                var temp = Path.Combine(Path.GetTempPath(), $"ziplang-workspace-{Guid.NewGuid():N}.zip");
                using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
                {
                    foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                    {
                        var relative = Path.GetRelativePath(Root, file);
                        if (relative.Split(Path.DirectorySeparatorChar).Any(x => x is ".git" or "bin" or "obj" or ".vs")) continue;
                        archive.CreateEntryFromFile(file, relative.Replace('\\', '/'), CompressionLevel.Optimal);
                    }
                }
                response.StatusCode = 200;
                response.ContentType = "application/zip";
                response.AddHeader("Content-Disposition", $"attachment; filename=\"{name}\"");
                await using (var stream = File.OpenRead(temp)) await stream.CopyToAsync(response.OutputStream);
                response.Close();
                File.Delete(temp);
                return;
            }

            await JsonAsync(response, 404, new { error = "Not found." });
        }
        catch (Exception ex)
        {
            try { await JsonAsync(context.Response, 400, new { error = ex.Message }); }
            catch { context.Response.Abort(); }
        }
    }

    private static string SafePath(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) throw new ArgumentException("File path is required.");
        var normalized = relative.Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(Root, normalized));
        var rootPrefix = Root.EndsWith(Path.DirectorySeparatorChar) ? Root : Root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Path escapes the workspace.");
        return full;
    }

    private static async Task JsonAsync(HttpListenerResponse response, int status, object value)
        => await WriteAsync(response, status, "application/json; charset=utf-8", JsonSerializer.Serialize(value, JsonOptions));

    private static async Task WriteAsync(HttpListenerResponse response, int status, string contentType, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        response.StatusCode = status;
        response.ContentType = contentType;
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes);
        response.Close();
    }

    private sealed record SaveRequest(string Path, string Content);
    private sealed record AiChatRequest(string Message, string? FilePath, string? FileContent);
    private sealed record ImportRequest(string Url);

    private const string WorkspaceHtml = """
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>ZipLang Workspace</title>
<style>
:root{color-scheme:dark;--bg:#0c0e15;--panel:#151a27;--panel2:#1d2434;--line:#2a3448;--text:#eef1fa;--muted:#929db2;--accent:#8965ff;--green:#5bd6a0}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:14px Inter,system-ui,sans-serif;height:100vh;overflow:hidden}
header{height:64px;border-bottom:1px solid var(--line);display:flex;align-items:center;justify-content:space-between;padding:0 22px;background:#10131c}
.brand{font-size:18px;font-weight:800;letter-spacing:.2px}.brand span{color:var(--accent)}.actions{display:flex;gap:9px}
button{border:1px solid var(--line);background:var(--panel2);color:var(--text);padding:10px 14px;border-radius:9px;cursor:pointer;font-weight:650}button.primary{background:var(--accent);border-color:var(--accent);color:white}button:disabled{opacity:.45;cursor:not-allowed}
main{height:calc(100vh - 64px);display:grid;grid-template-columns:290px 1fr;gap:0}.sidebar{border-right:1px solid var(--line);padding:18px;overflow:auto}.label{font-size:11px;text-transform:uppercase;letter-spacing:1.2px;color:var(--muted);font-weight:750;margin:4px 0 12px}
.import{background:var(--panel);border:1px solid var(--line);padding:14px;border-radius:12px;margin-bottom:22px}.import input{width:100%;background:#0c101a;color:var(--text);border:1px solid var(--line);padding:11px;border-radius:8px;margin:8px 0}
.import button{width:100%}.file{padding:9px 10px;border-radius:7px;color:#c7cee0;cursor:pointer;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}.file:hover,.file.active{background:#25213c;color:white}.empty{color:var(--muted);font-size:13px;line-height:1.6}
.editor{display:flex;flex-direction:column;min-width:0}.toolbar{height:49px;border-bottom:1px solid var(--line);display:flex;align-items:center;justify-content:space-between;padding:0 18px;color:var(--muted)}.editor textarea{flex:1;resize:none;background:#0e111a;color:#e4e9f5;border:0;outline:0;padding:22px;font:13px/1.7 ui-monospace,SFMono-Regular,Consolas,monospace;tab-size:4}.welcome{margin:auto;text-align:center;max-width:540px;padding:30px}.welcome h1{font-size:30px;margin:0 0 10px}.welcome p{color:var(--muted);line-height:1.7}.status{padding:10px 18px;border-top:1px solid var(--line);color:var(--muted);font-size:12px}.status.error{color:#ff9292}.status.ok{color:var(--green)}
.drawer{position:fixed;z-index:20;right:16px;top:78px;bottom:16px;width:min(390px,calc(100vw - 32px));background:#151a27;border:1px solid #343e55;border-radius:14px;box-shadow:0 20px 70px #0009;display:flex;flex-direction:column;padding:14px;gap:12px}
.drawer[hidden]{display:none}.drawerHead{display:flex;justify-content:space-between;align-items:center;font-size:16px}.close{font-size:22px;padding:3px 10px}.hint{color:var(--muted);font-size:12px;line-height:1.5}.messages{flex:1;overflow:auto;display:flex;flex-direction:column;gap:10px}.bubble{padding:11px 13px;border-radius:12px;line-height:1.55;white-space:pre-wrap;overflow-wrap:anywhere}.bubble.bot{background:#20283a}.bubble.user{background:#392b70;align-self:flex-end;max-width:92%}.composer{display:flex;flex-direction:column;gap:8px}.composer textarea{resize:vertical;min-height:70px;background:#0c101a;color:var(--text);border:1px solid var(--line);border-radius:9px;padding:10px;font:13px/1.5 inherit}.communityTools{display:grid;grid-template-columns:1fr 125px;gap:8px}.communityTools input,.communityTools select{min-width:0;background:#0c101a;color:var(--text);border:1px solid var(--line);border-radius:8px;padding:10px}.communityStats{font-size:11px;color:var(--muted);line-height:1.5}.communityList{flex:1;overflow:auto;display:flex;flex-direction:column;gap:10px}.projectCard{border:1px solid var(--line);background:#1c2332;border-radius:10px;padding:12px}.projectCard a{color:#c6b8ff;font-weight:700;text-decoration:none}.projectCard p{color:#b5bfd1;line-height:1.5;font-size:12px}.projectMeta{font-size:11px;color:var(--muted);margin:7px 0}.projectActions{display:flex;gap:8px;flex-wrap:wrap}.projectActions a,.projectActions button{font-size:11px;padding:7px 10px;border-radius:7px;border:1px solid var(--line);background:#252d40;color:#e7eaff;text-decoration:none;cursor:pointer}.projectLanguage{display:inline-block;border:1px solid #51427d;background:#2b2444;color:#d9ceff;border-radius:99px;padding:3px 8px;font-size:10px;margin-top:7px}.shareLink{display:block;text-align:center;padding:12px;background:var(--accent);border-radius:9px;color:white;text-decoration:none;font-weight:700}
@media(max-width:760px){.actions button{font-size:11px;padding:7px}.drawer{top:72px;right:8px;bottom:8px;width:calc(100vw - 16px)}}
@media(max-width:760px){main{grid-template-columns:210px 1fr}.sidebar{padding:12px}.actions button{padding:8px}.brand{font-size:15px}}
</style></head><body>
<header><div class="brand">ZIP<span>LANG</span> <small style="color:#8792a8;font-weight:500">WORKSPACE</small></div><div class="actions"><button id="community">Community</button><button id="ai">✦ AI Assistant</button><button id="refresh">Refresh</button><button id="export" class="primary">↓ Export ZIP</button></div></header>
<main><aside class="sidebar"><div class="import"><div class="label">Import from GitHub</div><input id="repo" placeholder="https://github.com/owner/repo"><button class="primary" id="import">Import Project ↗</button><p style="font-size:11px;color:var(--muted);line-height:1.5;margin:10px 0 0">Public repositories need no GitHub login. Private repositories require GITHUB_TOKEN in the runtime environment.</p></div>
<div class="label">Project files</div><div id="files" class="empty">No project imported yet. Paste a GitHub URL above.</div></aside>
<section class="editor"><div class="toolbar"><span id="filename">No file selected</span><button id="save" disabled>Save file</button></div><div id="welcome" class="welcome"><h1>Build something with ZipLang.</h1><p>Import a public GitHub repository, edit its files, and export your project as a ZIP. Everything runs locally on your computer.</p></div><textarea id="content" spellcheck="false" hidden></textarea><div id="status" class="status">Local workspace · 127.0.0.1 only</div></section></main>
<div id="aiPanel" class="drawer" hidden><div class="drawerHead"><strong>✦ ZipLang AI</strong><button class="close" data-close="aiPanel">×</button></div><div id="aiConfig" class="hint">Checking AI configuration…</div><div id="aiMessages" class="messages"><div class="bubble bot">Hi! I can explain ZipLang, draft code, debug errors, and help design your project. Configure an AI API key in your environment to begin.</div></div><div class="composer"><textarea id="aiPrompt" rows="3" placeholder="Ask ZipLang AI…"></textarea><button class="primary" id="aiSend">Send</button></div><div class="hint">AI requests are sent to your configured provider. API keys stay in your local environment.</div></div>
<div id="communityPanel" class="drawer communityDrawer" hidden><div class="drawerHead"><strong>🌐 ZipLang Community</strong><button class="close" data-close="communityPanel">×</button></div><p class="hint">Browse community-made projects. Open a repository, download its source ZIP, or import it into your local Workspace.</p><div class="communityTools"><input id="communitySearch" placeholder="Search projects…"><select id="communityLanguage"><option value="">All languages</option></select></div><div id="communityStats" class="communityStats">Loading language catalog…</div><div id="communityList" class="communityList">Loading community projects…</div><a id="shareProject" class="shareLink" href="https://github.com/idkshdcs/ziplang/issues/new?template=share-project.yml" target="_blank" rel="noopener">＋ Share your project on GitHub</a></div>
<script>
const $=id=>document.getElementById(id);let selected=null,dirty=false;
function status(message,type=''){ $('status').textContent=message;$('status').className='status '+type; }
async function api(url,options={}){const r=await fetch(url,options);if(!r.ok){let e={};try{e=await r.json()}catch{}throw new Error(e.error||('HTTP '+r.status));}return r;}
async function refresh(){const data=await (await api('/api/files')).json();const root=$('files');root.innerHTML='';if(!data.files.length){root.className='empty';root.textContent='No project imported yet. Paste a GitHub URL above.';return;}root.className='';for(const f of data.files){const el=document.createElement('div');el.className='file'+(selected===f.path?' active':'');el.textContent='▤  '+f.path;el.title=f.path;el.onclick=()=>openFile(f.path);root.appendChild(el);}}
async function openFile(path){if(dirty&&!confirm('Discard unsaved changes?'))return;const data=await (await api('/api/file?path='+encodeURIComponent(path))).json();selected=path;$('filename').textContent=path;$('content').value=data.content;$('content').hidden=false;$('welcome').hidden=true;$('save').disabled=false;dirty=false;await refresh();status('Opened '+path);}
$('content').addEventListener('input',()=>{dirty=true;status('Unsaved changes','error');});
$('save').onclick=async()=>{if(!selected)return;try{await api('/api/file',{method:'PUT',headers:{'Content-Type':'application/json'},body:JSON.stringify({path:selected,content:$('content').value})});dirty=false;status('Saved '+selected,'ok');}catch(e){status(e.message,'error');}};
$('import').onclick=async()=>{const url=$('repo').value.trim();if(!url)return status('Paste a GitHub repository URL first.','error');if(!confirm('Import this repository into the local workspace?'))return;try{$('import').disabled=true;status('Downloading repository archive…');await api('/api/import',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({url})});selected=null;dirty=false;$('content').hidden=true;$('welcome').hidden=false;$('filename').textContent='No file selected';$('save').disabled=true;await refresh();status('Repository imported successfully.','ok');}catch(e){status(e.message,'error');}finally{$('import').disabled=false;}};
$('export').onclick=async()=>{try{if(dirty&&!confirm('There are unsaved changes. Export the last saved version?'))return;const r=await api('/api/export',{method:'POST'});const blob=await r.blob();const a=document.createElement('a');a.href=URL.createObjectURL(blob);a.download='ZipLang-Project.zip';a.click();URL.revokeObjectURL(a.href);status('ZIP exported successfully.','ok');}catch(e){status(e.message,'error');}};
async function loadAiStatus(){try{const s=await(await api('/api/ai/status')).json();$('aiConfig').textContent=s.configured?'Ready · '+s.model+' · '+s.provider:'AI is not configured. Set ZIPLANG_AI_API_KEY (and optionally ZIPLANG_AI_MODEL / ZIPLANG_AI_ENDPOINT), then restart Workspace.';}catch(e){$('aiConfig').textContent=e.message;}}
function showPanel(id){$('aiPanel').hidden=id!=='aiPanel';$('communityPanel').hidden=id!=='communityPanel';}
$('ai').onclick=()=>{showPanel('aiPanel');loadAiStatus();};
$('community').onclick=async()=>{showPanel('communityPanel');await loadCommunity();};
document.querySelectorAll('[data-close]').forEach(b=>b.onclick=()=>showPanel(''));
function addBubble(text,kind){const el=document.createElement('div');el.className='bubble '+kind;el.textContent=text;$('aiMessages').appendChild(el);$('aiMessages').scrollTop=$('aiMessages').scrollHeight;return el;}
async function sendAi(){const message=$('aiPrompt').value.trim();if(!message)return;addBubble(message,'user');$('aiPrompt').value='';$('aiSend').disabled=true;const pending=addBubble('Thinking…','bot');try{const r=await api('/api/ai/chat',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({message,filePath:selected,fileContent:selected?$('content').value:null})});const data=await r.json();pending.textContent=data.answer;}catch(e){pending.textContent='AI error: '+e.message;}finally{$('aiSend').disabled=false;$('aiMessages').scrollTop=$('aiMessages').scrollHeight;}}
$('aiSend').onclick=sendAi;$('aiPrompt').addEventListener('keydown',e=>{if(e.key==='Enter'&&!e.shiftKey){e.preventDefault();sendAi();}});
let communityProjects=[];
function renderCommunity(){
 const root=$('communityList'),q=$('communitySearch').value.trim().toLowerCase(),lang=$('communityLanguage').value;
 const shown=communityProjects.filter(p=>(!lang||p.language===lang)&&(!q||(p.title+' '+p.description+' '+p.author+' '+p.language).toLowerCase().includes(q)));
 root.innerHTML='';
 if(!shown.length){root.textContent=communityProjects.length?'No projects match this search.':'No shared projects yet. Be the first to share one!';return;}
 for(const p of shown){
  const card=document.createElement('article');card.className='projectCard';
  const title=document.createElement('a');title.href=p.projectUrl||p.issueUrl;title.target='_blank';title.rel='noopener';title.textContent=p.title;
  const tag=document.createElement('div');tag.className='projectLanguage';tag.textContent=p.language;
  const desc=document.createElement('p');desc.textContent=p.description||'Community project';
  const meta=document.createElement('div');meta.className='projectMeta';meta.textContent='by '+p.author+' · '+new Date(p.createdAt).toLocaleDateString();
  const actions=document.createElement('div');actions.className='projectActions';
  const issue=document.createElement('a');issue.href=p.issueUrl;issue.target='_blank';issue.rel='noopener';issue.textContent='Submission details';actions.append(issue);
  if(p.projectUrl){
   const repo=document.createElement('a');repo.href=p.projectUrl;repo.target='_blank';repo.rel='noopener';repo.textContent='Open GitHub';actions.append(repo);
   const zip=document.createElement('a');zip.href=p.projectUrl.replace(/\\/$/,'')+'/archive/refs/heads/main.zip';zip.target='_blank';zip.rel='noopener';zip.textContent='Download ZIP';actions.append(zip);
   const imp=document.createElement('button');imp.textContent='Import to Workspace';imp.onclick=async()=>{if(!confirm('Import this project? Your current Workspace must be empty.'))return;try{await api('/api/import',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({url:p.projectUrl})});showPanel('');selected=null;dirty=false;await refresh();status('Community project imported.','ok');}catch(e){alert(e.message);}};actions.append(imp);
  }
  card.append(title,tag,desc,meta,actions);root.appendChild(card);
 }
}
async function loadCommunity(){
 const root=$('communityList');root.textContent='Loading community projects…';
 try{
  const data=await(await api('/api/community')).json();communityProjects=data.projects||[];
  const select=$('communityLanguage');select.innerHTML='<option value="">All languages</option>';
  for(const language of data.languages||[]){const option=document.createElement('option');option.value=language;option.textContent=language;select.append(option);}
  $('communityStats').textContent='Python represents '+Number(data.pythonLanguageSharePercent||0).toFixed(1)+'% of the supported language catalog (minimum requirement: 2%). · '+communityProjects.length+' shared projects';
  $('shareProject').href=data.submitUrl;renderCommunity();
 }catch(e){root.textContent='Could not load community projects: '+e.message;}
}
$('communitySearch').addEventListener('input',renderCommunity);
$('communityLanguage').addEventListener('change',renderCommunity);
$('refresh').onclick=()=>refresh().catch(e=>status(e.message,'error'));refresh().catch(e=>status(e.message,'error'));loadAiStatus();
</script></body></html>
""";
}
