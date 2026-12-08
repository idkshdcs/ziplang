using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

static class LimitClient
{
    public static async Task CheckAsync()
    {
        var url = Environment.GetEnvironmentVariable("ZIPLANG_LIMIT_URL");
        if (string.IsNullOrWhiteSpace(url)) { Console.WriteLine("[Info] Chưa cấu hình ZIPLANG_LIMIT_URL; bỏ qua giới hạn server ở môi trường local."); return; }
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        using var response = await client.PostAsync(url, JsonContent.Create(new { purpose = "zip-export" }));
        if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            throw new Exception("Bạn đã dùng hết 10 lượt xuất ZIP trong 1 giờ cho IP này. Hãy thử lại sau.");
        if (!response.IsSuccessStatusCode) throw new Exception($"Limit server trả về {(int)response.StatusCode}. Không thể xuất ZIP.");
    }
}

