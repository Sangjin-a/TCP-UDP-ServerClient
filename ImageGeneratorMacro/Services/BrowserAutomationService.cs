using System.IO;
using System.Net.Http;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;
using WebDriverManager;
using WebDriverManager.DriverConfigs.Impl;
using ImageGeneratorMacro.Models;

namespace ImageGeneratorMacro.Services;

public class BrowserAutomationService : IDisposable
{
    private IWebDriver? _driver;
    private readonly AppSettings _settings;
    private readonly Action<string> _log;
    private static readonly HttpClient _http = new();

    public BrowserAutomationService(AppSettings settings, Action<string> log)
    {
        _settings = settings;
        _log = log;
    }

    public void Initialize()
    {
        _log("ChromeDriver 초기화 중...");
        new DriverManager().SetUpDriver(new ChromeConfig());

        var options = new ChromeOptions();

        // 기존 Chrome 프로필 사용 (로그인 세션 유지)
        if (_settings.UseExistingChromeProfile && !string.IsNullOrEmpty(_settings.ChromeUserDataDir))
        {
            options.AddArgument($"--user-data-dir={_settings.ChromeUserDataDir}");
            options.AddArgument("--profile-directory=Default");
            _log($"Chrome 프로필 사용: {_settings.ChromeUserDataDir}");
        }

        // 자동 다운로드 설정
        Directory.CreateDirectory(_settings.SaveFolderPath);
        options.AddUserProfilePreference("download.default_directory", _settings.SaveFolderPath);
        options.AddUserProfilePreference("download.prompt_for_download", false);
        options.AddUserProfilePreference("download.directory_upgrade", true);
        options.AddUserProfilePreference("safebrowsing.enabled", true);

        options.AddArgument("--start-maximized");
        options.AddArgument("--disable-blink-features=AutomationControlled");
        options.AddExcludedArgument("enable-automation");

        _driver = new ChromeDriver(options);
        _driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromSeconds(3);
        _log("브라우저 시작 완료.");
    }

    public async Task<bool> GenerateImageAsync(string prompt, int index, CancellationToken ct)
    {
        if (_driver == null) throw new InvalidOperationException("브라우저가 초기화되지 않았습니다.");

        try
        {
            // 페이지 이동 (첫 번째 실행이거나 현재 URL이 대상이 아닐 때)
            var currentUrl = _driver.Url;
            if (!currentUrl.StartsWith(_settings.TargetUrl, StringComparison.OrdinalIgnoreCase))
            {
                _log($"페이지 이동: {_settings.TargetUrl}");
                _driver.Navigate().GoToUrl(_settings.TargetUrl);
                await Task.Delay(3000, ct);
            }

            ct.ThrowIfCancellationRequested();

            // 프롬프트 입력창 찾기
            var promptInput = FindElement(_settings.Selectors.PromptInput);
            if (promptInput == null)
            {
                _log("[오류] 프롬프트 입력창을 찾을 수 없습니다. 선택자 설정을 확인하세요.");
                return false;
            }

            // 기존 내용 지우고 새 프롬프트 입력
            _log($"프롬프트 입력: {prompt.Truncate(60)}");
            promptInput.Click();
            promptInput.SendKeys(Keys.Control + "a");
            promptInput.SendKeys(Keys.Delete);
            await Task.Delay(300, ct);
            promptInput.SendKeys(prompt);
            await Task.Delay(500, ct);

            ct.ThrowIfCancellationRequested();

            // 생성 버튼 클릭
            var generateBtn = FindGenerateButton();
            if (generateBtn == null)
            {
                _log("[오류] 생성 버튼을 찾을 수 없습니다. 선택자 설정을 확인하세요.");
                return false;
            }

            _log("생성 버튼 클릭...");
            ((IJavaScriptExecutor)_driver).ExecuteScript("arguments[0].click();", generateBtn);

            // 클릭 직후 잠깐 대기
            await Task.Delay(_settings.Selectors.WaitAfterClickSeconds * 1000, ct);
            ct.ThrowIfCancellationRequested();

            // 이미지 생성 완료 대기
            _log("이미지 생성 중... (대기)");
            var imageUrl = await WaitForImageAsync(ct);

            if (string.IsNullOrEmpty(imageUrl))
            {
                _log("[경고] 생성된 이미지를 찾지 못했습니다. 타임아웃 또는 선택자 문제일 수 있습니다.");
                // 스크린샷 저장 (디버그용)
                TakeDebugScreenshot(index);
                return false;
            }

            ct.ThrowIfCancellationRequested();

            // 이미지 다운로드
            var saved = await DownloadImageAsync(imageUrl, prompt, index, ct);
            if (saved)
                _log($"[완료] 이미지 저장: {saved}");

            return saved;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log($"[오류] {ex.Message}");
            TakeDebugScreenshot(index);
            return false;
        }
    }

    private IWebElement? FindElement(string cssSelector)
    {
        // 복수 선택자 시도 (쉼표로 구분된 것을 각각 시도)
        var selectors = cssSelector.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var sel in selectors)
        {
            try
            {
                var el = _driver!.FindElement(By.CssSelector(sel));
                if (el.Displayed) return el;
            }
            catch { }
        }
        return null;
    }

    private IWebElement? FindGenerateButton()
    {
        // 1) CSS 선택자로 시도
        var btn = FindElement(_settings.Selectors.GenerateButton);
        if (btn != null) return btn;

        // 2) 버튼 텍스트로 찾기 (JavaScript)
        try
        {
            var text = _settings.Selectors.GenerateButtonText.ToLower();
            var js = (IJavaScriptExecutor)_driver!;
            var result = js.ExecuteScript(
                @"var buttons = document.querySelectorAll('button, input[type=""submit""], [role=""button""]');
                  var txt = arguments[0];
                  for(var b of buttons){
                    if(b.textContent.toLowerCase().includes(txt) || b.value?.toLowerCase().includes(txt)){
                      return b;
                    }
                  }
                  return null;", text) as IWebElement;
            return result;
        }
        catch { }

        return null;
    }

    private async Task<string> WaitForImageAsync(CancellationToken ct)
    {
        var timeout = TimeSpan.FromSeconds(_settings.Selectors.WaitForGenerationSeconds);
        var deadline = DateTime.Now + timeout;
        var js = (IJavaScriptExecutor)_driver!;
        string previousSrc = "";

        // 로딩 전 현재 이미지 src 기억
        try
        {
            var img = FindElement(_settings.Selectors.ImageOutput);
            previousSrc = img?.GetAttribute("src") ?? "";
        }
        catch { }

        while (DateTime.Now < deadline)
        {
            ct.ThrowIfCancellationRequested();

            // 로딩 인디케이터가 사라질 때까지 대기
            bool isLoading = false;
            try
            {
                var loadingEl = FindElement(_settings.Selectors.LoadingIndicator);
                isLoading = loadingEl != null && loadingEl.Displayed;
            }
            catch { }

            if (!isLoading)
            {
                // 이미지 요소 찾기
                var imgEl = FindElement(_settings.Selectors.ImageOutput);
                if (imgEl != null)
                {
                    var src = imgEl.GetAttribute("src") ?? "";
                    // src가 있고, 이전과 다르면 새 이미지가 생성된 것
                    if (!string.IsNullOrEmpty(src) && src != previousSrc && !src.StartsWith("data:image/gif"))
                    {
                        _log($"이미지 URL 감지: {src.Truncate(80)}");
                        return src;
                    }
                }

                // 다운로드 버튼 확인
                if (!string.IsNullOrEmpty(_settings.Selectors.DownloadButton))
                {
                    var dlBtn = FindElement(_settings.Selectors.DownloadButton);
                    if (dlBtn != null)
                    {
                        var href = dlBtn.GetAttribute("href") ?? dlBtn.GetAttribute("data-url") ?? "";
                        if (!string.IsNullOrEmpty(href))
                        {
                            _log($"다운로드 URL 감지: {href.Truncate(80)}");
                            return href;
                        }
                        // 다운로드 버튼 클릭하고 이미지 찾기
                        _log("다운로드 버튼 클릭...");
                        dlBtn.Click();
                        await Task.Delay(2000, ct);
                        return "browser_downloaded";
                    }
                }
            }

            await Task.Delay(2000, ct);

            var elapsed = (int)(DateTime.Now - (deadline - timeout)).TotalSeconds;
            if (elapsed % 10 == 0)
                _log($"생성 대기 중... ({elapsed}초 / {_settings.Selectors.WaitForGenerationSeconds}초)");
        }

        return "";
    }

    private async Task<bool> DownloadImageAsync(string imageUrl, string prompt, int index, CancellationToken ct)
    {
        if (imageUrl == "browser_downloaded")
        {
            _log("브라우저가 자동으로 다운로드했습니다.");
            return true;
        }

        try
        {
            // 절대 URL로 변환
            if (imageUrl.StartsWith("//"))
                imageUrl = "https:" + imageUrl;
            else if (imageUrl.StartsWith("/"))
            {
                var uri = new Uri(_settings.TargetUrl);
                imageUrl = uri.Scheme + "://" + uri.Host + imageUrl;
            }

            Directory.CreateDirectory(_settings.SaveFolderPath);

            var safeName = new string(prompt.Take(30).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim();
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var ext = Path.GetExtension(new Uri(imageUrl).LocalPath);
            if (string.IsNullOrEmpty(ext)) ext = ".png";
            var fileName = $"{timestamp}_{index:D4}_{safeName}{ext}";
            var savePath = Path.Combine(_settings.SaveFolderPath, fileName);

            // Selenium 쿠키를 HttpClient에 전달
            var cookies = _driver!.Manage().Cookies.AllCookies;
            var cookieHeader = string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"));

            using var request = new HttpRequestMessage(HttpMethod.Get, imageUrl);
            if (!string.IsNullOrEmpty(cookieHeader))
                request.Headers.Add("Cookie", cookieHeader);
            request.Headers.Add("Referer", _settings.TargetUrl);
            request.Headers.Add("User-Agent", "Mozilla/5.0");

            var response = await _http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();

            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            await File.WriteAllBytesAsync(savePath, bytes, ct);

            _log($"저장 완료: {fileName} ({bytes.Length / 1024}KB)");
            return true;
        }
        catch (Exception ex)
        {
            _log($"[다운로드 오류] {ex.Message}");
            return false;
        }
    }

    private void TakeDebugScreenshot(int index)
    {
        try
        {
            if (_driver is ITakesScreenshot ss)
            {
                Directory.CreateDirectory(_settings.SaveFolderPath);
                var path = Path.Combine(_settings.SaveFolderPath, $"debug_{DateTime.Now:yyyyMMdd_HHmmss}_{index}.png");
                ss.GetScreenshot().SaveAsFile(path);
                _log($"디버그 스크린샷 저장: {path}");
            }
        }
        catch { }
    }

    public void Dispose()
    {
        try { _driver?.Quit(); } catch { }
        _driver = null;
    }
}

internal static class StringExtensions
{
    public static string Truncate(this string s, int max) =>
        s.Length <= max ? s : s[..max] + "...";
}
