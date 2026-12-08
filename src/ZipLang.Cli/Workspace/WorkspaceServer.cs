using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

static class WorkspaceServer
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "ziplang-workspace"));
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim MutationGate = new(1, 1);
    private static readonly Lazy<string> WorkspacePage = new(() => WorkspacePage.Value, LazyThreadSafetyMode.ExecutionAndPublication);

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
                _ = Task.Run(() => HandleAsync(context, port));
            }
        }
        catch (HttpListenerException) { }
        finally { listener.Close(); }
    }

    private static async Task HandleAsync(HttpListenerContext context, int port)
    {
        try
        {
            var request = context.Request;
            var response = context.Response;
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers["Cache-Control"] = "no-store";

            var host = request.Url?.Host;
            if (host is not ("127.0.0.1" or "localhost") || request.Url?.Port != port)
            {
                await JsonAsync(response, 403, new { error = "Workspace accepts localhost requests only." });
                return;
            }

            var origin = request.Headers["Origin"];
            if (!string.IsNullOrWhiteSpace(origin))
            {
                var expectedOrigin = request.Url?.GetLeftPart(UriPartial.Authority);
                if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
                    || !string.Equals(originUri.GetLeftPart(UriPartial.Authority), expectedOrigin, StringComparison.OrdinalIgnoreCase))
                {
                    await JsonAsync(response, 403, new { error = "Cross-origin Workspace requests are not allowed." });
                    return;
                }
            }

            if ((request.HttpMethod is "POST" or "PUT")
                && string.Equals(request.Headers["Sec-Fetch-Site"], "cross-site", StringComparison.OrdinalIgnoreCase))
            {
                await JsonAsync(response, 403, new { error = "Cross-site Workspace mutations are not allowed." });
                return;
            }

            if (request.ContentLength64 > 2 * 1024 * 1024 + 64 * 1024)
            {
                await JsonAsync(response, 413, new { error = "Request body is too large." });
                return;
            }

            if (request.HttpMethod == "OPTIONS")
            {
                response.StatusCode = 204;
                response.Close();
                return;
            }

            if (request.Url?.AbsolutePath == "/" && request.HttpMethod == "GET")
            {
                await WriteAsync(response, 200, "text/html; charset=utf-8", ZipLangIcons.ApplyToWorkspace(WorkspaceHtml));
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
                var files = ZipLangPathGuard.EnumerateFilesWithoutLinks(Root)
                    .Select(p => new { path = Path.GetRelativePath(Root, p).Replace('\\', '/'), size = new FileInfo(p).Length })
                    .OrderBy(x => x.path, StringComparer.OrdinalIgnoreCase).ToArray();
                await JsonAsync(response, 200, new { root = Root, files });
                return;
            }

            if (request.Url?.AbsolutePath == "/api/dashboard" && request.HttpMethod == "GET")
            {
                var allFiles = ZipLangPathGuard.EnumerateFilesWithoutLinks(Root)
                    .Where(p => !Path.GetRelativePath(Root, p).Replace('\\', '/').Equals(".ziplang/secret.key", StringComparison.OrdinalIgnoreCase))
                    .Select(p => new FileInfo(p))
                    .ToArray();
                var files = allFiles.Select(info => new
                {
                    path = Path.GetRelativePath(Root, info.FullName).Replace('\\', '/'),
                    size = info.Length,
                    modifiedUtc = info.LastWriteTimeUtc
                }).OrderByDescending(x => x.modifiedUtc).Take(12).ToArray();
                var extensions = allFiles
                    .GroupBy(info => string.IsNullOrEmpty(info.Extension) ? "(no extension)" : info.Extension.ToLowerInvariant())
                    .Select(group => new { extension = group.Key, count = group.Count() })
                    .OrderByDescending(x => x.count).Take(8).ToArray();
                var packageCount = 0;
                var packageManifest = Path.Combine(Root, ".ziplang", "packages.json");
                if (File.Exists(packageManifest))
                {
                    try
                    {
                        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(packageManifest));
                        var rootElement = document.RootElement;
                        if (rootElement.ValueKind == JsonValueKind.Array) packageCount = rootElement.GetArrayLength();
                        else if (rootElement.ValueKind == JsonValueKind.Object
                            && rootElement.TryGetProperty("packages", out var packages)
                            && packages.ValueKind == JsonValueKind.Array) packageCount = packages.GetArrayLength();
                        else if (rootElement.ValueKind == JsonValueKind.Object) packageCount = rootElement.EnumerateObject().Count();
                    }
                    catch (JsonException) { }
                }
                await JsonAsync(response, 200, new
                {
                    projectName = Directory.Exists(Root) ? new DirectoryInfo(Root).Name : "ZipLang Project",
                    root = Root,
                    fileCount = allFiles.Length,
                    totalBytes = allFiles.Sum(info => info.Length),
                    packageCount,
                    recentFiles = files,
                    extensions
                });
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
                await MutationGate.WaitAsync();
                try
                {
                    var path = SafePath(body.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllTextAsync(path, body.Content, new UTF8Encoding(false));
                    await JsonAsync(response, 200, new { saved = true, path = body.Path });
                }
                finally { MutationGate.Release(); }
                return;
            }

            if (request.Url?.AbsolutePath == "/api/import" && request.HttpMethod == "POST")
            {
                var body = await JsonSerializer.DeserializeAsync<ImportRequest>(request.InputStream, JsonOptions);
                if (body is null || string.IsNullOrWhiteSpace(body.Url)) { await JsonAsync(response, 400, new { error = "GitHub URL is required." }); return; }
                await MutationGate.WaitAsync();
                try
                {
                    if (Directory.EnumerateFileSystemEntries(Root).Any())
                    {
                        await JsonAsync(response, 409, new { error = "Workspace is not empty. Export or move the current project before importing another." });
                        return;
                    }
                    await GitHubImporter.ImportAsync(body.Url, Root);
                    await JsonAsync(response, 200, new { imported = true, root = Root });
                }
                finally { MutationGate.Release(); }
                return;
            }

            if (request.Url?.AbsolutePath == "/api/export" && request.HttpMethod == "POST")
            {
                await MutationGate.WaitAsync();
                var temp = Path.Combine(Path.GetTempPath(), $"ziplang-workspace-{Guid.NewGuid():N}.zip");
                try
                {
                    await LimitClient.CheckAsync();
                    using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
                    {
                        foreach (var file in ZipLangPathGuard.EnumerateFilesWithoutLinks(Root))
                        {
                            var relative = Path.GetRelativePath(Root, file);
                            var normalized = relative.Replace('\\', '/');
                            if (normalized.Split('/').Any(x => x is ".git" or "bin" or "obj" or ".vs")) continue;
                            if (normalized.Equals(".ziplang/secret.key", StringComparison.OrdinalIgnoreCase)) continue;
                            archive.CreateEntryFromFile(file, normalized, CompressionLevel.Optimal);
                        }
                    }
                    response.StatusCode = 200;
                    response.ContentType = "application/zip";
                    response.AddHeader("Content-Disposition", "attachment; filename=\"ZipLang-Project.zip\"");
                    await using (var stream = File.OpenRead(temp)) await stream.CopyToAsync(response.OutputStream);
                    response.Close();
                }
                finally
                {
                    if (File.Exists(temp)) File.Delete(temp);
                    MutationGate.Release();
                }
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
        return ZipLangPathGuard.EnsureWithinRoot(Root, full);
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
    private sealed record ImportRequest(string Url);

    private const string WorkspaceHtml = """
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>ZipLang Workspace</title>
<style>
:root{color-scheme:dark;--bg:#0c0e15;--panel:#151a27;--panel2:#1d2434;--line:#2a3448;--text:#eef1fa;--muted:#929db2;--accent:#d8d8d8;--green:#b8b8b8}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:14px Inter,system-ui,sans-serif;height:100vh;overflow:hidden}
header{height:64px;border-bottom:1px solid var(--line);display:flex;align-items:center;justify-content:space-between;padding:0 22px;background:#10131c}
.brand{font-size:18px;font-weight:800;letter-spacing:.2px;display:flex;align-items:center}.brand span{color:var(--accent)}.brandAvatar{width:32px;height:32px;object-fit:cover;border-radius:9px;margin-right:9px;box-shadow:0 3px 14px #0008}.zl-icon{width:16px;height:16px;display:inline-block;vertical-align:-3px;flex:none}.actions{display:flex;gap:9px}.fileIcon{display:inline-flex;align-items:center;margin-right:8px;color:var(--muted)}
button{border:1px solid var(--line);background:var(--panel2);color:var(--text);padding:10px 14px;border-radius:9px;cursor:pointer;font-weight:650}button.primary{background:#dedede;border-color:#dedede;color:#111}button:disabled{opacity:.45;cursor:not-allowed}
main{height:calc(100vh - 64px);display:grid;grid-template-columns:290px 1fr;gap:0}.sidebar{border-right:1px solid var(--line);padding:18px;overflow:auto}.label{font-size:11px;text-transform:uppercase;letter-spacing:1.2px;color:var(--muted);font-weight:750;margin:4px 0 12px}
.import{background:var(--panel);border:1px solid var(--line);padding:14px;border-radius:12px;margin-bottom:22px}.import input{width:100%;background:#0c101a;color:var(--text);border:1px solid var(--line);padding:11px;border-radius:8px;margin:8px 0}
.import button{width:100%}.file{padding:9px 10px;border-radius:7px;color:#c7cee0;cursor:pointer;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}.file:hover,.file.active{background:#303030;color:white}.empty{color:var(--muted);font-size:13px;line-height:1.6}
.editor{display:flex;flex-direction:column;min-width:0}.toolbar{height:49px;border-bottom:1px solid var(--line);display:flex;align-items:center;justify-content:space-between;padding:0 18px;color:var(--muted)}.editor textarea{flex:1;resize:none;background:#0e111a;color:#e4e9f5;border:0;outline:0;padding:22px;font:13px/1.7 ui-monospace,SFMono-Regular,Consolas,monospace;tab-size:4}.welcome{margin:auto;text-align:center;max-width:540px;padding:30px}.welcome h1{font-size:30px;margin:0 0 10px}.welcome p{color:var(--muted);line-height:1.7}.status{padding:10px 18px;border-top:1px solid var(--line);color:var(--muted);font-size:12px}.status.error{color:#d0d0d0}.status.ok{color:var(--green)}
.drawer{position:fixed;z-index:20;right:16px;top:78px;bottom:16px;width:min(390px,calc(100vw - 32px));background:#151a27;border:1px solid #343e55;border-radius:14px;box-shadow:0 20px 70px #0009;display:flex;flex-direction:column;padding:14px;gap:12px}
.drawer[hidden]{display:none}.drawerHead{display:flex;justify-content:space-between;align-items:center;font-size:16px}.close{font-size:22px;padding:3px 10px}.hint{color:var(--muted);font-size:12px;line-height:1.5}.messages{flex:1;overflow:auto;display:flex;flex-direction:column;gap:10px}.bubble{padding:11px 13px;border-radius:12px;line-height:1.55;white-space:pre-wrap;overflow-wrap:anywhere}.bubble.bot{background:#20283a}.bubble.user{background:#343434;align-self:flex-end;max-width:92%}.composer{display:flex;flex-direction:column;gap:8px}.composer textarea{resize:vertical;min-height:70px;background:#0c101a;color:var(--text);border:1px solid var(--line);border-radius:9px;padding:10px;font:13px/1.5 inherit}.communityTools{display:grid;grid-template-columns:1fr 125px;gap:8px}.communityTools input,.communityTools select{min-width:0;background:#0c101a;color:var(--text);border:1px solid var(--line);border-radius:8px;padding:10px}.communityStats{font-size:11px;color:var(--muted);line-height:1.5}.communityList{flex:1;overflow:auto;display:flex;flex-direction:column;gap:10px}.projectCard{border:1px solid var(--line);background:#1c2332;border-radius:10px;padding:12px}.projectCard a{color:#e0e0e0;font-weight:700;text-decoration:none}.projectCard p{color:#b5bfd1;line-height:1.5;font-size:12px}.projectMeta{font-size:11px;color:var(--muted);margin:7px 0}.projectActions{display:flex;gap:8px;flex-wrap:wrap}.projectActions a,.projectActions button{font-size:11px;padding:7px 10px;border-radius:7px;border:1px solid var(--line);background:#252d40;color:#e7eaff;text-decoration:none;cursor:pointer}.projectLanguage{display:inline-block;border:1px solid #555;background:#292929;color:#e5e5e5;border-radius:99px;padding:3px 8px;font-size:10px;margin-top:7px}.shareLink{display:block;text-align:center;padding:12px;background:#dedede;border-radius:9px;color:#111;text-decoration:none;font-weight:700}
@media(max-width:760px){.actions button{font-size:11px;padding:7px}.drawer{top:72px;right:8px;bottom:8px;width:calc(100vw - 16px)}}
@media(max-width:760px){main{grid-template-columns:210px 1fr}.sidebar{padding:12px}.actions button{padding:8px}.brand{font-size:15px}}
</style></head><body>
<header><div class="brand"><img class="brandAvatar" src="{{avatar}}" alt="">ZIP<span>LANG</span> <small style="color:#8792a8;font-weight:500">WORKSPACE</small></div><div class="actions"><button id="dashboard">{{icon:dashboard}} Dashboard</button><button id="community">{{icon:community}} Community</button><button id="refresh">{{icon:refresh}} Refresh</button><button id="export" class="primary">{{icon:download}} Export ZIP</button></div></header>
<main><aside class="sidebar"><div class="import"><div class="label">Import from GitHub</div><input id="repo" placeholder="https://github.com/owner/repo"><button class="primary" id="import">Import Project {{icon:external-link}}</button><p style="font-size:11px;color:var(--muted);line-height:1.5;margin:10px 0 0">Public repositories need no GitHub login. Private repositories require GITHUB_TOKEN in the runtime environment.</p></div>
<div class="label">Project files</div><div id="files" class="empty">No project imported yet. Paste a GitHub URL above.</div></aside>
<section class="editor"><div class="toolbar"><span id="filename">No file selected</span><button id="save" disabled>Save file</button></div><div id="welcome" class="welcome"><h1>Build something with ZipLang.</h1><p>Import a public GitHub repository, edit its files, and export your project as a ZIP. Everything runs locally on your computer.</p></div><textarea id="content" spellcheck="false" hidden></textarea><div id="status" class="status">Local workspace · 127.0.0.1 only</div></section></main>
<div id="dashboardPanel" class="drawer" hidden style="left:16px;right:16px;top:78px;width:auto;bottom:16px;max-width:none">
<div class="drawerHead"><strong>{{icon:dashboard}} Project Dashboard</strong><button class="close" data-close="dashboardPanel">{{icon:close}}</button></div>
<p class="hint">A quick overview of the project currently stored in this local Workspace. Sensitive project secret files are excluded from these statistics.</p>
<div id="dashboardStats" class="communityTools" style="grid-template-columns:repeat(3,minmax(0,1fr))"></div>
<div style="display:grid;grid-template-columns:minmax(0,1.4fr) minmax(240px,1fr);gap:16px;min-height:0;flex:1;overflow:auto">
<section><div class="label">Recently changed files</div><div style="overflow:auto"><table style="width:100%;border-collapse:collapse;font-size:12px"><thead><tr style="color:var(--muted);text-align:left"><th style="padding:10px;border-bottom:1px solid var(--line)">File</th><th style="padding:10px;border-bottom:1px solid var(--line)">Size</th><th style="padding:10px;border-bottom:1px solid var(--line)">Modified</th></tr></thead><tbody id="dashboardFiles"></tbody></table></div></section>
<section><div class="label">File types</div><div id="dashboardTypes" class="communityList"></div><div class="label" style="margin-top:18px">Project location</div><div id="dashboardRoot" class="hint" style="overflow-wrap:anywhere"></div></section>
</div><div class="projectActions"><button id="dashboardRefresh">{{icon:refresh}} Refresh data</button><button id="dashboardOpenFiles">Open file list</button></div>
</div>
<div id="communityPanel" class="drawer communityDrawer" hidden><div class="drawerHead"><strong>{{icon:community}} ZipLang Community</strong><button class="close" data-close="communityPanel">{{icon:close}}</button></div><p class="hint">Browse community-made projects. Open a repository, download its source ZIP, or import it into your local Workspace.</p><div class="communityTools"><input id="communitySearch" placeholder="Search projects…"><select id="communityLanguage"><option value="">All languages</option></select></div><div id="communityStats" class="communityStats">Loading language catalog…</div><div id="communityList" class="communityList">Loading community projects…</div><a id="shareProject" class="shareLink" href="https://github.com/idkshdcs/ziplang/issues/new?template=share-project.yml" target="_blank" rel="noopener">{{icon:plus}} Share your project on GitHub</a></div>
<script>
const $=id=>document.getElementById(id);let selected=null,dirty=false;
function status(message,type=''){ $('status').textContent=message;$('status').className='status '+type; }
async function api(url,options={}){const r=await fetch(url,options);if(!r.ok){let e={};try{e=await r.json()}catch{}throw new Error(e.error||('HTTP '+r.status));}return r;}
async function refresh(){const data=await (await api('/api/files')).json();const root=$('files');root.innerHTML='';if(!data.files.length){root.className='empty';root.textContent='No project imported yet. Paste a GitHub URL above.';return;}root.className='';for(const f of data.files){const el=document.createElement('div');el.className='file'+(selected===f.path?' active':'');const fileIcon=document.createElement('span');fileIcon.className='fileIcon';fileIcon.innerHTML='{{icon:file}}';el.appendChild(fileIcon);el.appendChild(document.createTextNode(f.path));el.title=f.path;el.onclick=()=>openFile(f.path);root.appendChild(el);}}
async function openFile(path){if(dirty&&!confirm('Discard unsaved changes?'))return;const data=await (await api('/api/file?path='+encodeURIComponent(path))).json();selected=path;$('filename').textContent=path;$('content').value=data.content;$('content').hidden=false;$('welcome').hidden=true;$('save').disabled=false;dirty=false;await refresh();status('Opened '+path);}
$('content').addEventListener('input',()=>{dirty=true;status('Unsaved changes','error');});
$('save').onclick=async()=>{if(!selected)return;try{await api('/api/file',{method:'PUT',headers:{'Content-Type':'application/json'},body:JSON.stringify({path:selected,content:$('content').value})});dirty=false;status('Saved '+selected,'ok');}catch(e){status(e.message,'error');}};
$('import').onclick=async()=>{const url=$('repo').value.trim();if(!url)return status('Paste a GitHub repository URL first.','error');if(!confirm('Import this repository into the local workspace?'))return;try{$('import').disabled=true;status('Downloading repository archive…');await api('/api/import',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({url})});selected=null;dirty=false;$('content').hidden=true;$('welcome').hidden=false;$('filename').textContent='No file selected';$('save').disabled=true;await refresh();status('Repository imported successfully.','ok');}catch(e){status(e.message,'error');}finally{$('import').disabled=false;}};
$('export').onclick=async()=>{try{if(dirty&&!confirm('There are unsaved changes. Export the last saved version?'))return;const r=await api('/api/export',{method:'POST'});const blob=await r.blob();const a=document.createElement('a');a.href=URL.createObjectURL(blob);a.download='ZipLang-Project.zip';a.click();URL.revokeObjectURL(a.href);status('ZIP exported successfully.','ok');}catch(e){status(e.message,'error');}};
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
   const zip=document.createElement('a');zip.href='https://api.github.com/repos/'+p.projectUrl.slice('https://github.com/'.length).replace(/\/$/,'')+'/zipball';zip.target='_blank';zip.rel='noopener';zip.textContent='Download ZIP';actions.append(zip);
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
function showPanel(id){$('communityPanel').hidden=id!=='communityPanel';}
function formatBytes(bytes){if(bytes<1024)return bytes+' B';const units=['KB','MB','GB'];let value=bytes/1024,index=0;while(value>=1024&&index<units.length-1){value/=1024;index++;}return value.toFixed(1)+' '+units[index];}
async function loadDashboard(){
 const data=await(await api('/api/dashboard')).json();
 const stats=$('dashboardStats');stats.innerHTML='';
 const cards=[['Files',data.fileCount],['Total size',formatBytes(data.totalBytes)],['Registered packages',data.packageCount]];
 for(const [label,value] of cards){const card=document.createElement('div');card.className='projectCard';const small=document.createElement('div');small.className='hint';small.textContent=label;const strong=document.createElement('div');strong.style.cssText='font-size:25px;font-weight:800;margin-top:6px';strong.textContent=value;card.append(small,strong);stats.append(card);}
 const body=$('dashboardFiles');body.innerHTML='';
 for(const file of data.recentFiles||[]){const tr=document.createElement('tr');for(const value of [file.path,formatBytes(file.size),new Date(file.modifiedUtc).toLocaleString()]){const td=document.createElement('td');td.style.cssText='padding:10px;border-bottom:1px solid var(--line);overflow-wrap:anywhere';td.textContent=value;tr.append(td);}body.append(tr);}
 if(!body.children.length){const tr=document.createElement('tr'),td=document.createElement('td');td.colSpan=3;td.textContent='No project files yet.';td.style.padding='12px';tr.append(td);body.append(tr);}
 const types=$('dashboardTypes');types.innerHTML='';
 for(const item of data.extensions||[]){const row=document.createElement('div');row.className='projectCard';row.style.cssText='display:flex;justify-content:space-between;gap:12px';const name=document.createElement('strong');name.textContent=item.extension;const count=document.createElement('span');count.textContent=item.count+' files';row.append(name,count);types.append(row);}
 if(!types.children.length)types.textContent='No file types to show.';
 $('dashboardRoot').textContent=data.root;
}
$('dashboard').onclick=async()=>{showPanel('dashboardPanel');try{await loadDashboard();}catch(e){$('dashboardRoot').textContent=e.message;}};
$('dashboardRefresh').onclick=()=>loadDashboard().catch(e=>$('dashboardRoot').textContent=e.message);
$('dashboardOpenFiles').onclick=()=>{showPanel('');refresh().catch(e=>status(e.message,'error'));};
$('community').onclick=async()=>{showPanel('communityPanel');await loadCommunity();};
document.querySelectorAll('[data-close]').forEach(b=>b.onclick=()=>showPanel(''));
$('communitySearch').addEventListener('input',renderCommunity);
$('communityLanguage').addEventListener('change',renderCommunity);
$('refresh').onclick=()=>refresh().catch(e=>status(e.message,'error'));refresh().catch(e=>status(e.message,'error'));
</script></body></html>
""";
}
