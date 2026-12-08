using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

static class Examples
{
    public const string Starter = """"
    # ZipLang starter — Python-like syntax
    namezip = "MyProject"

    createfolder "src"
    createfile "src/main.py"
    addfile "src/main.py" = """
    print("Hello from ZipLang!")
    """

    window "My ZipLang App":
        theme = "dark"
        background = "#10131c"
        width = 960
        height = 640
        text "Welcome to ZipLang!"
        button "Download ZIP":
            color = "#7857ff"
            icon = "download"
            action = "downloadzip"
        embed "ProjectInfo":
            title = "My Project"
            description = "Built with ZipLang"
            color = "#7857ff"
            footer = "ZipLang 0.2.2"

    buttondownloadzip = True
    """";
}

