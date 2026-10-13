namespace Svm.Common.Http;

public class JiraAgent
{
    //private HttpClientHandler httpHandler;
    //private HttpClient client;
    //private string _cookieFilePath = "JiraCookies.json";

    public string Username { get; }
    public string Password { get; }

    public JiraAgent(string username, string password)
    {
        Username = username;
        Password = password;
        //httpHandler = new HttpClientHandler()
        //{
        //    AllowAutoRedirect = true,
        //    UseCookies = true
        //};
        //client = new HttpClient(httpHandler);
    }

    //private string baseUrl = "https://it.rentaltracker.net";


    //private async Task LoginInternal()
    //{
    //    httpHandler = new HttpClientHandler()
    //    {
    //        AllowAutoRedirect = true,
    //        UseCookies = true
    //    };
    //    client = new HttpClient(httpHandler)
    //    {
    //        Timeout = TimeSpan.FromSeconds(10)
    //    };

    //    var url = baseUrl.AddToUrl("login.jsp");
    //    var req = new HttpRequestMessage(HttpMethod.Post, url);
    //    var postData = $"os_username={Username}&os_password={Password}&os_destination=&user_role=&atl_token=&login=Log+In";
    //    req.Content = postData.ToFormUrlencodedContent();
    //    req.Headers.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,image/apng,*/*;q=0.8,application/signed-exchange;v=b3;q=0.7");
    //    req.Headers.Add("Accept-Language", "en-US,en;q=0.9");
    //    req.Headers.Add("Cache-Control", "max-age=0");
    //    req.Headers.Add("Sec-Ch-Ua", "\"Not:A-Brand\";v=\"99\", \"Microsoft Edge\";v=\"145\", \"Chromium\";v=\"145\"");
    //    req.Headers.Add("Sec-Ch-Ua-Mobile", "?0");
    //    req.Headers.Add("Sec-Ch-Ua-Platform", "\"Windows\"");
    //    req.Headers.Add("Sec-Fetch-Dest", "document");
    //    req.Headers.Add("Sec-Fetch-Mode", "navigate");
    //    req.Headers.Add("Sec-Fetch-Site", "same-origin");
    //    req.Headers.Add("Sec-Fetch-User", "?1");
    //    req.Headers.Add("Upgrade-Insecure-Requests", "1");
    //    req.Headers.Referrer = new Uri(url);
    //    _ = await client.SendAsync(req);
    //    SaveCookies();
    //}

    //public async Task<bool> Login(bool reset)
    //{
    //    if (reset)
    //    {
    //        await LoginInternal();
    //        return await IsLoggedIn();
    //    }
    //    else
    //    {
    //        if (!await IsLoggedIn())
    //        {
    //            LoadCookies();
    //            if (!await IsLoggedIn())
    //            {
    //                await LoginInternal();
    //                return await IsLoggedIn();
    //            }
    //        }
    //    }
    //    return true;
    //}

    private object GetBranchSpeceficName(string a)
    {
        if (a.Equals("dev", StringComparison.OrdinalIgnoreCase))
        {
            return "";
        }
        return $"-{a.Split("/").Last()}";
    }


    //private void LoadCookies()
    //{
    //    if (File.Exists(_cookieFilePath))
    //    {
    //        try
    //        {
    //            var json = File.ReadAllText(_cookieFilePath);
    //            var cookieList = JsonSerializer.Deserialize<List<CookieData>>(json);

    //            if (cookieList != null)
    //            {
    //                foreach (var cookieData in cookieList)
    //                {
    //                    var cookie = new Cookie(cookieData.Name, cookieData.Value, cookieData.Path, cookieData.Domain)
    //                    {
    //                        Expires = cookieData.Expires,
    //                        HttpOnly = cookieData.HttpOnly,
    //                        Secure = cookieData.Secure
    //                    };
    //                    httpHandler.CookieContainer.Add(cookie);
    //                }
    //            }
    //        }
    //        catch (Exception ex)
    //        {
    //            Console.WriteLine($"Error loading cookies: {ex.Message}");
    //        }
    //    }
    //}

    //public void SaveCookies()
    //{
    //    try
    //    {
    //        var cookieCollection = httpHandler.CookieContainer.GetCookies(new Uri("https://it.rentaltracker.net"));
    //        var cookieList = new List<CookieData>();

    //        foreach (Cookie cookie in cookieCollection)
    //        {
    //            cookieList.Add(new CookieData
    //            {
    //                Name = cookie.Name,
    //                Value = cookie.Value,
    //                Domain = cookie.Domain,
    //                Path = cookie.Path,
    //                Expires = cookie.Expires,
    //                HttpOnly = cookie.HttpOnly,
    //                Secure = cookie.Secure
    //            });
    //        }

    //        var json = JsonSerializer.Serialize(cookieList, new JsonSerializerOptions { WriteIndented = true });
    //        File.WriteAllText(_cookieFilePath, json);
    //    }
    //    catch (Exception ex)
    //    {
    //        Console.WriteLine($"Error saving cookies: {ex.Message}");
    //    }
    //}

    //public void DeleteCookies()
    //{
    //    _cookieFilePath.DeleteIfExist();
    //}

    //private async Task<bool> IsLoggedIn()
    //{
    //    var s = await client.GetAsync("https://it.rentaltracker.net/secure/ViewProfile.jspa");
    //    return s.RequestMessage.RequestUri.AbsolutePath != "/login.jsp";
    //}

    //public async Task<TaskInfo> GetTaskInfo(string taskUrl)
    //{
    //    await Login(false);
    //    var hss = JsonSerializer.Serialize(httpHandler.CookieContainer);
    //    var sss = httpHandler.CookieContainer.GetAllCookies();


    //    var html = await (await client.GetAsync(taskUrl)).Content.ReadAsStringAsync();
    //    var match = Regex.Match(html, "<title>(.*)</title>");
    //    var match1 = Regex.Match(html, "<meta name=\"ajs-app-title\" content=\"(.*?)\">");
    //    var x = match.Groups[1].Value.Replace($"- {match1.Groups[1].Value}", "").Trim();
    //    var match2 = Regex.Match(x, @"\[(.*)\]\s(.*)");
    //    var title = match2.Groups[2].Value;
    //    var code = match2.Groups[1].Value;

    //    var n = new TaskInfo()
    //    {
    //        Code = code,
    //        Url = taskUrl.Trim(),
    //        Title = title,
    //    };
    //    return n;
    //}

    public string MakeUrl(string branchName, string targetBranch)
    {
        return $"https://gitlab.npgnasr.com/web/RTProSLWeb/-/merge_requests/new?merge_request[source_branch]={branchName}&merge_request[target_branch]={targetBranch}";
    }

    //public void GetAllTasks()
    //{
    //    throw new NotImplementedException();
    //}

    //public void Logout()
    //{
    //    DeleteCookies();
    //}
}



