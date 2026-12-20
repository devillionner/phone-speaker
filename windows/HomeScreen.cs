namespace PhoneSpeaker;

/// Icon and web-app manifest for "Add to Home Screen": the page then opens full screen, without browser bars.
/// No start_url on purpose — the shortcut keeps the address it was added from, key included.
internal static class HomeScreen
{
    public static readonly byte[] Icon = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAALQAAAC0CAIAAACyr5FlAAACGklEQVR42u3dUW6DMBRFQRux/y3Tj3xXUcXzg17PLCBu0IkDjTFjAAAAAAAAAAAAAAAAAAAAAAAAAAAA6ea6l76ua9NjOqc4ZBGeyKEME2dTHMpIOhqHY6GPvq8VXK384SOScvL+9QiknZyei8/Yt7o8+ZKIrxXEYdrY4F2bORAH4kAciANxIA7EQYrTIRhBv9PW/ogjjtG2Hqzh5/vPEFWJ+FoJXNhRNZY4OqaN/iU/JSOKI7CMqnHFkbxM8Obo4nBfgjh2XV18529wKZuzIKg8RTNHzlKx8lcWR9QiwtrXF0fa8tLCUcSBOBAH4kAciANxIA7EgTgQB4gDcSAOxIE4EAejaRGoOPQhDn2Ig08fb0hEHKYQcehDHPoQh1MQcfDoFCIOfTwRx55PfFv9rjuPqpnDKchDcbzknzmRp40NY52FGx39tomMJ4qu62Ppnfu+VoY9HTrimHs+1S13t4/DLnr/MYuew3zYZdGE0XrOMefcOZF17735oJ42ajVnFMRxuSR96IPx1KfMpawJQxzKEIcyPMZLFmYOZYiDF5YhDmWIg9UnpP7jOdxlD+JAHIgDcSAOxIE4EAfiQByIA8SBOBDHsOnP8lHEYVMocWzQR/kruzXBozPMHCPqdvuev0EciGPLyePm6OKI7eP+uOLI7KNkRHEE9lE1lvuU+q9jL1ttAQAAAAAAAAAAAAAAAAAAAAAAAADQ7AdZX4/emkpkfgAAAABJRU5ErkJggg==");

    public const string Manifest = """
{"name":"Екран з ПК","short_name":"Екран з ПК","display":"standalone","orientation":"any",
 "background_color":"#000000","theme_color":"#000000",
 "icons":[{"src":"/icon.png","sizes":"180x180","type":"image/png","purpose":"any"}]}
""";
}
