namespace PhoneSpeaker;

/// Icon and web-app manifest for "Add to Home Screen": the page then opens full screen, without browser bars.
/// No start_url on purpose — the shortcut keeps the address it was added from, key included.
internal static class HomeScreen
{
    public static readonly byte[] Icon = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAALQAAAC0CAIAAACyr5FlAAACnklEQVR42u3dIVLDQBSA4SXTU1RUoxAYFDfgItUYDB6D5iLcAMUN0AjOgahBkMx0+naTffv9B8g2ma+bpEmTq5vn2yL912QTCA7BITgEh+AQHIJDcAgOwSHBITgEh+AQHIJDcAgOwSE4JDgEh+AQHIJDcAgOwSE4BIcEh+AQHIJDcAgOwSE4lKVdvUX/vH2PuU33xwMcWCytfgIiExkmzkY4yMi0NSbbgg9nK1rvgHThK3L99D7Cpvx6eZjbMp0enO6qLn0QFn9Xdo6I3YqKX0hNG0OstZlDcAgOwSE4BIfgEBwqrq2obO46bexFHDhSXb6PvQnNbiXhjR1RY8GR85afkBHhIBIOPuBQ8TuHGkweTmVLmhuCwu9QNHPkuVUsfMlwpLqJMHb5cGS7vTRwFDgEh+AQHIJDcAgOwSE4BIfgkOAQHIJDcAgOwaGZPh7v4FAfPuDgA47efGyBCBymEDj4gIMPOByCwKFVpxA4+FgDR6bX0mxnrVv6MHM4BCnrPJ/j9DUa/B1v9Yjcv372gWN/PMw9RGbM/UsCH3YrHVd75pg2+2xlrSsj/phjYeeijljU2q2YP6puh2Yyap2tnLbLsFNIva9HSxl1T2VNIV3LOA+Hg4lxWDiVJQMOMuAgwzvesDBzkAGHNisDDjLgUO0DUr94ls2/FNLMITgEh+AQHIJDcAgOCQ7BITgEh+AQHIJDZaVHUQSOAkcqH7HLhyOPj/Al+2tC/gdEmTnKUH+3b/MZ4BAcQ04eF44OR1ofl48LR04fISPCkdBH1FhOZVv7qPpPp1iCcIx4fmu3IjgEh+AQHIJDcAgOwSHBITgEh+AQHIJDcAgOwSE4BIcEh+AQHIJDcAgOwSE4BIfgkOAQHIJDcAgOwSE4BIeS9gvsh68uDBWMxgAAAABJRU5ErkJggg==");

    public const string Manifest = """
{"name":"Екран з ПК","short_name":"Екран з ПК","display":"standalone","orientation":"any",
 "background_color":"#000000","theme_color":"#000000",
 "icons":[{"src":"/icon.png","sizes":"180x180","type":"image/png","purpose":"any"}]}
""";
}
