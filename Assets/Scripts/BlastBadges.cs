using UnityEngine;

// Small original pixel badges. Each row is read left to right, top to bottom.
internal static class BlastBadges
{
    static readonly string[] Art =
    {
        "............ /..rr........ /.rrwr....... /.rrrrw...... /.rrrrrw..... /..rrrwwr.... /..rrwwrrrw.. /.wwwrrrrrrr. /.wwwwwwwwww. /..bbbbbbbbb.",
        "....pp.pp... /...pww.pwp.. /.p.ppp.ppp.p /ppp.......pp /ppp..ppp..pp /.p..pwwpp.p. /...pwwpppp.. /..ppppppppp. /..ppppppppp. /...ppp.ppp..",
        "..m....m.... /..mm..mm.... /..mmmmmm.... /..mkmmkm.... /..mmmmmm.... /.mmwwmmmm... /mmwwmmmmmm.m /mmmmmmmmmmmm /.bbbbbbbbbb. /............",
        "........wwwr /......wwwwrr /.....wwbbwwr /...rrwbbbww. /..rrwwbbww.. /....bwwwr... /..y..bwr.... /.yry..rr.... /yry..r...... /yy..........",
        "...wwwwww... /.wwbbbbbbww. /.bwwwwwwwwb. /.rrrwwrrrrr. /.rrwwwwrrwr. /.rwkwwwwwwr. /.rrwwwwrrwr. /.rrrwwrrrrr. /.bbbbbbbbbb. /..wwwwwwww..",
        ".....mm..... /....mmm..... /...mmmmmm..m /.mmwwmmmmm.m /mmkmmmmmmmmm /mmmmmmmmmmmm /.bbbbbbbbm.m /...bbbb....m /.....bb..... /............",
        "....y..r.... /..yryyyryy.. /.yrryyryrry. /wwwwwwwwwwww /rrrrrrrrrrrr /.rrrwwwwrrr. /.rrwrrrrwrr. /..rrrrrrrr.. /..bbbbbbbb.. /............",
        "..yyy..yyy.. /.yywwwwwwyy. /yywkkkkkkwyy /yywkbbkkkwyy /.yywwwwwwyy. /..yyyyyyyy.. /.yyybbbbyyy. /yyryywwyyryy /yyryyyyyyryy /..bbbbbbbb..",
        "..wwwwwwww.. /.wbbbbbbbbw. /.yyyyyyyyyy. /.ykkyyyykky. /.ykkkyykkky. /.yyyykkyyyy. /.yyyyyyyyyy. /.yyykkkkyyy. /.yykkkkkkyy. /..bbbbbbbb..",
        ".w........w. /.ww......ww. /.wwwwwwwwww. /wwwwwwwwwwww /wkkkwwwwkkkw /wkykwwwwkykw /wwwwwrrwwwww /.wwwwkkwwww. /..wwwkkwww.. /....wwww...."
    };

    public static Texture2D Make(BlastItem id)
    {
        string[] rows = Art[(int)id].Replace(" ", "").Split('/');
        var image = new Texture2D(12, 10, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        for (int y=0; y<10; y++)
        for (int x=0; x<12; x++)
        {
            char c = rows[y][x];
            Color32 color = c switch {
                'r' => new Color32(254,91,78,255), 'p' => new Color32(255,139,185,255),
                'm' => new Color32(86,235,195,255), 'b' => new Color32(91,138,208,255),
                'y' => new Color32(255,201,48,255), 'w' => new Color32(255,251,224,255),
                'k' => new Color32(33,25,50,255), _ => default
            };
            image.SetPixel(x,9-y,color);
        }
        image.Apply(false,true);
        return image;
    }
}
