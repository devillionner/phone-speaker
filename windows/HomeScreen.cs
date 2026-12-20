namespace PhoneSpeaker;

/// Icon and web-app manifest for "Add to Home Screen": the page then opens full screen, without browser bars.
/// No start_url on purpose — the shortcut keeps the address it was added from, key included.
internal static class HomeScreen
{
    public static readonly byte[] Icon = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAALQAAAC0CAIAAACyr5FlAAACEklEQVR42u3dQXKDMBBFQUFx/yvjhbfOIsVogK/uA1g2eRECGxgDAAAAAAAAAAAAAAAAAAAAAAAAAABIt8176fM8F92m2yYOWYQnsivDxNkUhzKStsZuW+ijb7eCo5V//IvErN5X2wKHFXvth03at9qtcEccS00bkZ/azIE4EAfiQByIA3EgDlIcNsEI+p629hScOEbbCdOGr12+Q1QlYrcS+MOOqrHE0TFt9H9VWzKiOALLqBpXHMk/E7w4ujh8cS+OVX9dfOU9OJTNmVfKWzRz5Oxxyl9ZHFFrkdrXF0faKrVwFHEgDsSBOBAH4kAciANxIA7EAeJAHIgDcSAOxMF4x+2OxaEPcehDHDF9PCERcZhCxKEPcehDHJYg4uDWKUQc+rgjjjUf+Tb7U3duVTOHJchNcTzkZE7ksrFhrKPw4u6/3q5His7rY+qV+3Yrwz0dOuJY86FuwXf72N1F741Z9Gzn3V0WTRita462tN0S7q2P1DCFvH17Hs54Pv8Pede/mUNZE4Y4lCEOZXiMlyzMHMoQB888/heHMsTB1AWpM57DVfYgDsSBOBAH4kAciANxIA7EgThAHIgDcQw3/Zk+ijjcFEocC/RR/souTfDoDDPHWPQHw1fegzgQx5KTx8XRxRHbx/VxxZHZR8mI4gjso2os1ylFHce68AwAAAAAAAAAAAAAAAAAAAAAAAAAgJ8+wRax2FAwVh0AAAAASUVORK5CYII=");

    public const string Manifest = """
{"name":"PhoneSpeaker","short_name":"PhoneSpeaker","display":"standalone","orientation":"any",
 "background_color":"#02030A","theme_color":"#02030A",
 "icons":[{"src":"/icon.png","sizes":"180x180","type":"image/png","purpose":"any"}]}
""";
}
