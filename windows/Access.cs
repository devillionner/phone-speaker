using System.Security.Cryptography;
using System.Text;

namespace PhoneSpeaker;

/// Secret key that must be in every request (it is part of the QR-code link).
internal static class Access
{
    private static string? token;

    public static string Token
    {
        get
        {
            if (token != null) return token;
            var t = Settings.Get("token", "");
            if (t.Length < 16)
            {
                t = Convert.ToBase64String(RandomNumberGenerator.GetBytes(15)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
                Settings.Set("token", t);
            }
            return token = t;
        }
    }

    public static bool Allowed(Dictionary<string, string> query)
    {
        if (!query.TryGetValue("k", out var k) || k.Length == 0) return false;
        var a = Encoding.UTF8.GetBytes(k);
        var b = Encoding.UTF8.GetBytes(Token);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    public const string LockedPage = """
<!doctype html><html lang="uk"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1"><title>Екран з ПК</title>
<style>body{margin:0;background:#000;color:#eee;font-family:-apple-system,system-ui,sans-serif;display:flex;
align-items:center;justify-content:center;height:100vh;text-align:center;padding:24px;box-sizing:border-box}</style>
</head><body><div id="m"></div>
<script>
var k = null;
try { k = localStorage.getItem('k'); } catch (e) {}
if (k && location.search.indexOf('k=') < 0) location.replace('/?k=' + encodeURIComponent(k));
else {
  try { localStorage.removeItem('k'); } catch (e) {}
  document.getElementById('m').innerHTML = '🔒<br><br>Відскануй QR-код у вікні PhoneSpeaker на ноутбуці.';
}
</script></body></html>
""";
}
