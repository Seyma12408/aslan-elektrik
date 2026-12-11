using System.Text;

namespace AslanElektrik.Web.Services;

/// <summary>
/// Yazdırılabilir barkod üretir (SVG). 13 haneli geçerli kodlar EAN-13, diğerleri Code 128-B olarak çizilir.
/// Dış kütüphane gerektirmez; etiket sayfası ve testler için kullanılır.
/// </summary>
public static class BarcodeSvg
{
    /* ---------- EAN-13 ---------- */
    private static readonly string[] L = ["0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011"];
    private static readonly string[] G = ["0100111", "0110011", "0011011", "0100001", "0011101", "0111001", "0000101", "0010001", "0001001", "0010111"];
    private static readonly string[] R = ["1110010", "1100110", "1101100", "1000010", "1011100", "1001110", "1010000", "1000100", "1001000", "1110100"];
    private static readonly string[] Parity = ["LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"];

    /// <summary>12 hanenin EAN-13 kontrol hanesi.</summary>
    public static int Ean13Check(string twelve)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++) sum += (twelve[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return (10 - sum % 10) % 10;
    }

    public static bool IsEan13(string? code) =>
        code is { Length: 13 } && code.All(char.IsAsciiDigit) && Ean13Check(code[..12]) == code[12] - '0';

    private static string Ean13Modules(string code)
    {
        var sb = new StringBuilder("101");
        var parity = Parity[code[0] - '0'];
        for (var i = 1; i <= 6; i++) sb.Append(parity[i - 1] == 'L' ? L[code[i] - '0'] : G[code[i] - '0']);
        sb.Append("01010");
        for (var i = 7; i <= 12; i++) sb.Append(R[code[i] - '0']);
        sb.Append("101");
        return sb.ToString();
    }

    /* ---------- Code 128-B ---------- */
    private static readonly string[] C128 =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213", "221312", "231212", "112232", "122132", "122231", "113222",
        "123122", "123221", "223211", "221132", "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211", "212123", "212321",
        "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313", "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121",
        "313121", "211331", "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111", "314111", "221411", "431111", "111224",
        "111422", "121124", "121421", "141122", "141221", "112214", "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141", "214121", "412121", "111143", "111341", "131141", "114113",
        "114311", "411113", "411311", "113141", "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    private static string Code128Modules(string text)
    {
        var codes = new List<int> { 104 }; // Start B
        foreach (var ch in text) codes.Add(ch is >= ' ' and <= '~' ? ch - 32 : '?' - 32);
        var sum = codes[0];
        for (var i = 1; i < codes.Count; i++) sum += codes[i] * i;
        codes.Add(sum % 103);
        codes.Add(106); // Stop
        var sb = new StringBuilder();
        foreach (var c in codes)
        {
            var pattern = C128[c];
            for (var i = 0; i < pattern.Length; i++) sb.Append(i % 2 == 0 ? '1' : '0', pattern[i] - '0');
        }
        return sb.ToString();
    }

    /// <summary>Barkod SVG'si (insan okunur yazı HTML tarafında basılır).</summary>
    public static string Svg(string code, int height = 60)
    {
        code = code.Trim();
        var modules = IsEan13(code) ? Ean13Modules(code) : Code128Modules(code);
        const int quiet = 10;
        var width = modules.Length + quiet * 2;
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {width} {height}\" preserveAspectRatio=\"none\" shape-rendering=\"crispEdges\" role=\"img\" aria-label=\"Barkod {System.Net.WebUtility.HtmlEncode(code)}\">");
        sb.Append($"<rect width=\"{width}\" height=\"{height}\" fill=\"#fff\"/><path fill=\"#000\" d=\"");
        var x = 0;
        while (x < modules.Length)
        {
            if (modules[x] == '1')
            {
                var start = x;
                while (x < modules.Length && modules[x] == '1') x++;
                sb.Append($"M{start + quiet} 0h{x - start}v{height}h-{x - start}z");
            }
            else x++;
        }
        sb.Append("\"/></svg>");
        return sb.ToString();
    }
}
