using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// A single point-filtered sheet for the HUD and menus. Each glyph leaves one texel for its ink
    /// contour. Rows read left to right, top to bottom. Dots are transparent and # is interior ink.
    /// </summary>
    public static partial class MineIcons
    {
        private const int Size = 16;
        private const int Columns = 8;
        private const int Rows = 10;
        private const int Width = Columns * Size;
        private static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();
        private static Texture2D sheet;

        // The list and skill web have different special actions. Unknown IDs in
        // either screen use the same plain upgrade icon.
        internal static string UpgradeGlyph(string id) => id switch
        {
            "player.range" => "dig_range",
            "player.backpack" or "crew.backpack" => "backpack",
            "player.power" or "crew.power" or "player.maxStamina" => "dig_power",
            "player.mineRate" or "crew.range" => "dig_speed",
            "player.moveSpeed" or "crew.moveSpeed" => "boot",
            "economy.sell" => "sell",
            "crew.recruit" => "recruit",
            "crew.talent" => "talent",
            _ => "upgrade"
        };

        public static Sprite Get(string key)
        {
            if (string.IsNullOrEmpty(key))
            { return null; }
            if (sheet == null)
            { Build(); }
            Sprite sprite;
            return icons.TryGetValue(key, out sprite) ? sprite : null;
        }

        public static bool IsPixel(Sprite sprite)
        {
            return sheet != null && sprite != null && sprite.texture == sheet;
        }

        private static Color32 Paint(char code)
        {
            switch (code)
            {
                case '#': return new Color32(24, 23, 36, 255);
                case 'w': return new Color32(255, 245, 219, 255);
                case 'h': return new Color32(255, 233, 148, 255);
                case 'y': return new Color32(255, 202, 67, 255);
                case 'O': return new Color32(223, 135, 47, 255);
                case 'b': return new Color32(168, 89, 45, 255);
                case 'l': return new Color32(116, 61, 48, 255);
                case 'u': return new Color32(68, 36, 51, 255);
                case 'i': return new Color32(185, 224, 235, 255);
                case 's': return new Color32(120, 161, 188, 255);
                case 'd': return new Color32(70, 96, 129, 255);
                case 'a': return new Color32(56, 50, 73, 255);
                case 'm': return new Color32(167, 255, 213, 255);
                case 'g': return new Color32(83, 216, 162, 255);
                case 'G': return new Color32(43, 128, 107, 255);
                case 'p': return new Color32(255, 172, 143, 255);
                case 'r': return new Color32(244, 94, 74, 255);
                case 'v': return new Color32(181, 50, 66, 255);
                case 'P': return new Color32(198, 166, 255, 255);
                case 'V': return new Color32(116, 86, 177, 255);
                case 'B': return new Color32(64, 113, 202, 255);
                default: throw new System.ArgumentException("Unknown icon colour " + code);
            }
        }

        private static void Build()
        {
            var names = new List<string>(Columns * Rows);
            var pixels = new Color32[Width * Size * Rows];
            Color32 ink = Paint('#');

            void Outline(int index)
            {
                if (pixels[index].a == 0)
                { pixels[index] = ink; }
            }

            void Tile(string key, params string[] rows)
            {
                int index = names.Count;
                int width = rows[0].Length;
                if (index >= Columns * Rows || width > Size - 2 || rows.Length > Size - 2)
                { throw new System.ArgumentException("Icon outside sheet " + key); }
                names.Add(key);
                int x = index % Columns * Size + (Size - width) / 2;
                int y = index / Columns * Size + Size - 1 - (Size - rows.Length) / 2;
                for (int row = 0; row < rows.Length; row++)
                {
                    string line = rows[row];
                    if (line.Length != width)
                    { throw new System.ArgumentException("Inconsistent icon width " + key); }
                    for (int col = 0; col < width; col++)
                    {
                        char c = line[col];
                        if (c == '.')
                        { continue; }
                        int p = (y - row) * Width + x + col;
                        pixels[p] = Paint(c);
                        Outline(p - 1);
                        Outline(p + 1);
                        Outline(p - Width);
                        Outline(p + Width);
                    }
                }
            }

            Tile("coin",
                "....hyyyyy....",
                "..hwwwhhyyyO..",
                ".hwyyOOOOyyyO.",
                ".hwyObbbbOyyO.",
                "hwyObyhhyyOyyO",
                "hhyOhhwwyyOyyO",
                "hhyOhwwhyyOyyO",
                "hyyOhwhyyyOyOO",
                "yyyOhyyyyOOhOO",
                ".yyOyyyyOOhyO.",
                ".yyhhOOOhhyyb.",
                "..OyyyyyyyOb..",
                "...bOOOOObb...",
                ".....bbbb.....");

            Tile("pickaxe",
                "....iiiss....",
                "..iwwwwiis...",
                "....diiwsiis.",
                "......dsyiwis",
                "......#yOsiwi",
                ".....#yOb#dis",
                "....#yOb#..si",
                "...#yOb#...di",
                "..#yOb#.....i",
                ".#yOb#......s",
                "#yOb#.......d",
                "lyb#........d",
                "lb#..........",
                ".b...........");

            Tile("dig_range",
                "wmm........wmm",
                "m............g",
                "m..iiiss.....g",
                "....wwiiis....",
                "......dywis...",
                "......yO#si...",
                ".....yOb..s...",
                "....yOb...s...",
                "...yOb....d...",
                "..lyb.....d...",
                "..lb..........",
                "m............m",
                "m............m",
                "ggg........ggg");

            Tile("backpack",
                ".....bbbll....",
                "....b#..#l....",
                "..yyOOOOOOOl..",
                ".hhyyyyyyyOOb.",
                ".hyOOOOOOOObl.",
                ".OObl##llbbll.",
                ".bll#whh#llul.",
                "hbyy#yyO#OOull",
                "ybhhl##lbbbuly",
                "ObhOOOOOOblubl",
                "bbyblllllblulb",
                "lbyyyOOOOblull",
                ".lbbblllllluu.",
                "..luuuuuuuuu..");

            Tile("heart",
                "..prrr..prrr..",
                ".pwwrrrprrrrv.",
                "pwwprrrrrrrrrv",
                "pwprrrrrrrrrrv",
                "pprrrrrrrrrrrv",
                "prrrrrrrrrrrvv",
                ".rrrrrrrrrrvv.",
                "..rrrrrrrrvv..",
                "...rrrrrrvv...",
                "....rrrrvv....",
                ".....rrvv.....",
                "......vv......");

            Tile("stamina",
                "......hyyyyy",
                ".....hwhyyy.",
                "....hwhyyy..",
                "...hwhyyy...",
                "..hwhyyy....",
                ".hwhyyy.....",
                "hwyyyyyyyyy.",
                "yyyyyyyyyyO.",
                "OOOOOyyyyO..",
                "....yyyyO...",
                "...yyyOO....",
                "..yyOO......",
                ".yyO........",
                ".O..........");

            Tile("boot",
                ".iiisssssd....",
                ".isdddddda....",
                ".lOOOOObbl....",
                ".blyyyybbb....",
                ".bbbllllll....",
                ".blyyyybbl....",
                ".blbbblllb....",
                ".bbOOObbbll...",
                ".bbOOOyhyybb..",
                ".bbObbOyyyyybl",
                ".bblbbbbbbbbbl",
                ".lllllllllllll",
                ".ssdsssssssssd",
                ".ddd.dd.dd.dd.");

            Tile("carry_light",
                "..........wwm.",
                "........wwwmmG",
                "......wwmmgmgG",
                ".....wwmmgGggG",
                "....wwmmgGggGG",
                "...wwmmgGggG..",
                "..wwmmgGggGG..",
                "..wmmgGgg.....",
                ".wmmgGggGG....",
                ".wmgGgg.......",
                ".mGggG........",
                ".iG...........",
                "si............",
                "d.............");

            Tile("dig_speed",
                ".......iiiss..",
                ".....wwwwiwis.",
                ".......dsyiwis",
                "........yOdis.",
                "hhhh...yOb.si.",
                "......yOb...d.",
                "..yyylyb....d.",
                "....lyb.....s.",
                "....yb........",
                "yyyly.........",
                "..ly..........",
                ".Ol...........");

            Tile("dig_power",
                "....iiisss....",
                "...iwwwwiss...",
                "..iwwiisdds...",
                "..iiisssddd...",
                "...ssdddyb....",
                "....dddyb...r.",
                "......yb...yr.",
                ".....yb..#hyy.",
                "....yb..ryyyrr",
                "...yb...ryyhr.",
                "..yb...rhywwyr",
                ".ly...rryyyyyr",
                ".b......r.yr..",
                "..........r...");

            Tile("helmet",
                "....hhyyyy....",
                "...hwwyyOyy...",
                "..hwwyyOy#ww..",
                ".hwhyyyO#wwwh.",
                ".hhyyyyO#wwwh.",
                ".hyyyyOyO#hh..",
                ".yOOOOOOOOObb.",
                "hwhhyyyyyyyyyO",
                "yyyyOOOOOOOObb",
                "bbbbbbbbbbbbb.");

            Tile("miner",
                "...lb.....lb..",
                "..l......l....",
                "..l.hhyyyO....",
                "..lhwyylO#ww..",
                ".hwwyyyO#wwwh.",
                ".hyyyyyO#wwwh.",
                ".yOOOOOOO#hhO.",
                "hwhyyyyyyyyyyO",
                "OOOOOOOOOOObbb",
                ".##aaaaaaaaa#.",
                "..aawwaaawwa..",
                "..aawwaaawwa..",
                "...#aaaaaa#...",
                ".....####.....");

            Tile("crew",
                "..hhyy........",
                ".hwyOyh.......",
                "hwyO#wwh.hhyy.",
                "hhhyyhhOhwyOyh",
                "bbbbbbyhwyO#wh",
                ".awaw#hhyyyyyO",
                ".#aaa#OOOOOOOb",
                "..###.aawwaaww",
                ".iisOsaawwaaww",
                "siidds.#aaaa#.",
                "siddds..####..",
                ".dddddiiyyssi.",
                ".....siddddda.",
                ".....ddaaaaaa.");

            Tile("recruit",
                "..bb....bb....",
                ".b.....b......",
                ".b.hhhhyy.....",
                ".hwwyyy#ww....",
                ".hyyyyO#wwh...",
                ".yOOOOOO#hO...",
                "hwhyyyyyyyyO..",
                "OOOOOOOOObbb..",
                ".aawwaaww#.mm.",
                ".aawwaaww#.mg.",
                "..#aaaaa#wmmmg",
                "...####.#mgggg",
                "..iiyysi.#.mg.",
                ".dddaaadd..gg.");

            Tile("talent",
                "...ppp...ppp.",
                "...rrr...rrr.",
                "..rrvrr.rrvrr",
                "..rvvrr.rrvvr",
                "..rvllyyyllvr",
                "...yyhwwwyyO.",
                "..yhyOOOOOyyO",
                "..yhyOOwOOyyO",
                "..yhywwwwwyyO",
                "..yhyOwwwOyOO",
                "..yhyOwOwOyOO",
                "...OyyyyyyOO.",
                "....OOOOOOb..");

            Tile("upgrade",
                "......ww......",
                ".....whhy.....",
                "....whhhhy....",
                "...whhyyyyO...",
                "..whhyyyyyyO..",
                ".whyyyyyyyyyO.",
                "whyyyyyyyyyyyO",
                "OOOOhyyyyyOOOO",
                "....hyyyyO....",
                "....hyyyyO....",
                "....OyyyyO....",
                "....OOOOOO....",
                "....hyyyyO....",
                "....OOOOOb....");

            Tile("resume",
                "..whhhhhhhhh.",
                ".wwdddddddddh",
                ".wdswwiiswhdh",
                ".wdshyyOiwhdh",
                ".wdsaiaiwwhdh",
                ".wddaaaaawhdh",
                ".wwwwwwwhhhhy",
                ".wwdddddddhhy",
                ".wwwwwwwwhhhy",
                ".wwdddddhhhhy",
                ".wwwwwwwhhhhy",
                ".wwddddlrrrhy",
                ".whhhhhlrvvhy",
                ".yyyyyylv.vyy");

            Tile("sell",
                "....hyy..yh..",
                "....hyOyyOb..",
                ".....yOOOb...",
                "....bbllbl...",
                "....yhhyyO...",
                "...hwhyyOOO..",
                "..hwhyybOOOO.",
                ".hwhhybbbbbOO",
                ".hhyylhbhyyOO",
                ".hyyybbbbbOOO",
                ".yyyyOybhybOO",
                ".yyyybbbbbOOb",
                "..OOOOObOOOb.",
                "...bbllllbb..");

            Tile("sign_sell",
                "......bb......",
                "......Ob......",
                ".hyyyyOyyyyyy.",
                "hwwwwhhhhhhhyO",
                "hwyOOOObbOOOyO",
                "hyObyOwhyybOyO",
                "hyOyhwwwOybOyO",
                "hyOyywhyyybOyO",
                "yyOOOOObbOOOyO",
                "yhhhhyyyyyyyOO",
                "bbbbbbbbbbbbbb",
                "......Ob......",
                "......Ob......",
                "......bl......");

            Tile("speed",
                "ww.....ww.....",
                "whyy...whyy...",
                ".hyyy...hyyy..",
                "..yyyy...yyyy.",
                "...yyyO...yyyO",
                "...yyOO...yyOO",
                "..yyOO...yyOO.",
                ".yyOO...yyOO..",
                "yyOO...yyOO...",
                "OO.....OO.....");

            Tile("play",
                "hw..........",
                "hwhh........",
                "hwwyyy......",
                "hhwyyyyy....",
                "hhyyyyyyyy..",
                "hyyyyyyyyyyO",
                "hyyyyyyyyyyO",
                "hyyyyyyyyyOO",
                "hyyyyyyyOO..",
                "hyyyyyOO....",
                "hyyOO.......",
                "hyO.........",
                "OO..........");

            Tile("plus",
                ".....wwww.....",
                ".....whhy.....",
                ".....whhy.....",
                ".....whhy.....",
                ".....whhy.....",
                "wwwwwhhhyhhhh.",
                "whhhhhhhyyyyyy",
                "whyyyyyyyyyyyO",
                "yOOOOyyyyOOOOO",
                ".....hyyO.....",
                ".....hyyO.....",
                ".....hyyO.....",
                ".....hyyO.....",
                ".....OOOO.....");

            Tile("pause",
                "wwwi..wwwi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "whhi..whhi",
                "ssss..ssss");

            Tile("exit",
                "bbbbbbbbb.....",
                "yhhhhyyyOb....",
                "yObbbbbOOb....",
                "yOllluuOOb....",
                "yOllluu#...p..",
                "yOllluu#...pr.",
                "yOlww#pppppprr",
                "yOlhh#rrrrrrrv",
                "yOllluu####rv.",
                "yOllluu#...v..",
                "yOllluuOOb....",
                "yOllluuOOb....",
                "yOlllllOOb....",
                "bblllllbbl....");

            Tile("check",
                "............m.",
                "...........mmg",
                "..........mmgg",
                ".........mmgg.",
                "........mmgg..",
                ".m.....mmgg...",
                "mmg...mmgg....",
                ".mmg.mmgg.....",
                "..mmmmgg......",
                "...mmgg.......",
                "....gg........");

            // Solid ink for leaving a window. Destructive actions get a separate silhouette.
            Tile("window_close",
                "##........##",
                "###......###",
                ".###....###.",
                "..###..###..",
                "...######...",
                "....####....",
                "....####....",
                "...######...",
                "..###..###..",
                ".###....###.",
                "###......###",
                "##........##");

            Tile("delete_save",
                "....pppp....",
                "...prrrrp...",
                "pppppppppppp",
                "rrrrrrrrrrrr",
                "............",
                ".prrrrrrrrv.",
                ".pr#rr#rr#v.",
                ".pr#rr#rr#v.",
                ".pr#rr#rr#v.",
                ".pr#rr#rr#v.",
                ".pr#rr#rr#v.",
                ".prrrrrrrrv.",
                "..vvvvvvvv..");

            Tile("close",
                "pp........pp",
                "prr......prr",
                ".rrr....prr.",
                "..rrr..prr..",
                "...rrrprr...",
                "....rrrr....",
                "...prrrrv...",
                "..prrvvrrv..",
                ".prrv..vrrv.",
                "prrv....vrrv",
                "rrv......vrr",
                "vv........vv");

            Tile("lock",
                "....wwii....",
                "...wisdis...",
                "..wid..dis..",
                "..wi....is..",
                "..is....sd..",
                "..is....sd..",
                ".yhhhhhhhhy.",
                "hwwyyyyyyyyO",
                "hyhhh##hyyyO",
                "hyyh####yyyO",
                "hyyy####yyyO",
                "yyyyy##yyOOb",
                "yOOOOOOOOOOb",
                ".bbbbbbbbbb.");

            Tile("dynamite",
                ".........y..p",
                ".......y.hhy.",
                "........hwwyy",
                "......ssyhhy.",
                ".....s..r..y.",
                "..pppsppp....",
                ".prvrprvrpr..",
                ".prvrprvrpr..",
                ".prvrprvrpr..",
                ".iisssssssd..",
                ".ddaaaaaaad..",
                ".prvrprvrpr..",
                ".rrvrprvrvr..",
                ".vvvvrvvvvv..");

            Tile("depth",
                "iiss..........",
                "is......ww....",
                "is......wi....",
                "isss....wi....",
                "is......wi....",
                "is......wi....",
                "iss...wwwiii..",
                "is....wmmmmg..",
                "is.....wmmg...",
                "isss....mg....",
                "is............",
                "isddddddddddss",
                "isssssssssssdd");

            Tile("clock",
                ".....hhyy.....",
                "...hwwwhyyy...",
                "..hyiw#wwwyy..",
                ".hyiww#wwwwyO.",
                ".hiwww#wwwwwO.",
                "hwiwww#wwwwwyO",
                "hwiwww#wwwwwyO",
                "ywiwww####wwyO",
                "yhiiwwwwwwwwyO",
                ".yhiiwwwwwwyO.",
                ".ywhiiiiihhyO.",
                "..OyyhhhhyyO..",
                "...OOyyyyOO...",
                ".....bbbb.....");

            Tile("sun",
                "......hh......",
                "..h...yy...h..",
                "..yy......yy..",
                ".....hyyy.....",
                "....hwhhyy....",
                "...hwhhyyyy...",
                "hy.hhyyyyyO.yh",
                "hy.hyyyyyyO.yh",
                "...yyyyyyOO...",
                "....yyyyOO....",
                ".....OOOb.....",
                "..yy......yy..",
                "..h...yy...h..",
                "......hh......");

            Tile("moon",
                ".....wi......",
                "...wwi.......",
                "..wwi........",
                ".wwi.....h...",
                ".wwi....hwh..",
                "wwis.....h...",
                "wwis.........",
                "wwiis........",
                "iwwiis.....wi",
                ".iwwiiissswi.",
                ".iwwwiiwwwis.",
                "..iiwwwwiis..",
                "...iiiiiss...",
                ".....sss.....");

            Tile("cloud",
                "......wwi.....",
                ".....wwwwi....",
                "....wwwwwwi...",
                "..wwwiwwwwii..",
                ".wwwiwwwwwwii.",
                "wwwwwwwwwwwiwi",
                "iwwwwwwiiiiiii",
                ".siiiiiiissss.",
                "..sssssssss...");

            Tile("rain",
                "......wwi.....",
                ".....wwwwi....",
                "....wwwwwwi...",
                "..wwwiwwwwii..",
                ".wwwiwwwwwwii.",
                "iwwwwwwiiiiiii",
                ".siiiiiiissss.",
                "..sssssssss...",
                "...i...i...i..",
                "..i...i...i...",
                "....i...i.....",
                "...s...s......");

            Tile("snow",
                "......wwi.....",
                ".....wwwwi....",
                "....wwwwwwi...",
                "..wwwiwwwwii..",
                ".wwwiwwwwwwii.",
                "iwwwwwwiiiiiii",
                ".siiiiiiissss.",
                "..sssssssss...",
                "...w.....w....",
                "..iii...iii...",
                "...i.....i....",
                "......w.......",
                ".....iii......",
                "......i.......");

            Tile("fog",
                "....wwwiiii...",
                "..iwwwwwws....",
                ".iiiiiiiiiiis.",
                "...sssssss....",
                "wwiiiiiii.....",
                "..sssssssss...",
                "....iiiiiiiiis",
                "...sssss......");

            Tile("warning",
                "......hh......",
                "......hy......",
                ".....hhyy.....",
                ".....hyyy.....",
                "....hh##yy....",
                "....hy##yy....",
                "...hyy##yyy...",
                "...hyy##yyy...",
                "..hyyy##yyyy..",
                "..hyyyyyyyyy..",
                ".hyyyy##yyyyy.",
                ".hyyyy##yyyyy.",
                "hyyyyyyyyyyyyy",
                "OOOOOOOOOOOOOO");

            Tile("speaker",
                "......ii......",
                ".....iws...y..",
                "....iwws....y.",
                "ii#iwwws..y..O",
                "iw#iwwis...O.O",
                "is#iwiis...O.O",
                "is#iiiis...O.O",
                "dd#siiss..y..O",
                "....siis....y.",
                ".....sss...y..",
                "......dd......");

            Tile("settings",
                ".....iwwi.....",
                ".ii..wssd..ii.",
                "iwiiwissssissd",
                ".ssiiissssddd.",
                "..iissdddaas..",
                "wwisd....aasdd",
                "wissd....aasdd",
                "iissd....aasdd",
                "isssd....aasda",
                "..issdddaad...",
                ".iiisssssddds.",
                "issdwwiiissddd",
                ".sd..issd..dd.",
                ".....sssd.....");

            Tile("save",
                "isssssssssss.",
                "iwhhhhhhhhhsd",
                "iwllllll#hhsd",
                "iwllllll#hhsd",
                "ihllllll#hhsd",
                "ihyyyyyyyyysd",
                "isssssssssssd",
                "is#########sd",
                "is#wwwwwwh#sd",
                "is#whssssh#sd",
                "is#wwwwwwh#sd",
                "is#whssssh#sd",
                "is#whhhhhh#sd",
                "ddaaaaaaaaaad");

            Tile("restart",
                "....wwiiii....",
                "..wwwiiissss..",
                ".iwi......si..",
                ".iw........sd.",
                ".iw........sd.",
                ".iw.......isd.",
                ".iw.....wiisdd",
                ".iw......iisd.",
                ".iw.......id..",
                ".iwi.......d..",
                "..iww.........",
                "...iwwiiii....",
                ".....sssss....");

            Tile("chevron_right",
                "ww.....",
                "wwi....",
                ".iwi...",
                "..iwi..",
                "...iwi.",
                "....iis",
                "....iis",
                "...iis.",
                "..iis..",
                ".iis...",
                "iis....",
                "ss.....");

            Tile("chevron_down",
                "wi........wi",
                "iwi......iwi",
                ".iwi....iwi.",
                "..iwi..iwi..",
                "...iwiisi...",
                "....iiis....",
                ".....ss.....");

            Tile("goal",
                "iw..........",
                "iwppprrrr...",
                "iwprrrrrrrr.",
                "iwprrrrrrvvv",
                "iwprrrvvv...",
                "iwvvv.......",
                "iw..........",
                "iw..........",
                "iw..........",
                "is..........",
                "is..........",
                "is..........",
                "issss.......",
                "dddda.......");

            Tile("map",
                "...ww.....ww",
                ".wwhhyy..whh",
                "wwhhhyyywhhh",
                "whyywhyywhhh",
                "whhhhhyrhhrh",
                "whiihhyyrhyh",
                "whhihhyryyrh",
                "whihhyyhhhhy",
                "wiiihyyyhyyy",
                "hhihhyyyhyyy",
                "hhhhhyyyhyyO",
                "hhyyhyyyhy..",
                "hy...Oyy....");

            Tile("menu",
                "wwwwwwwwwwwwww",
                "ssssssssssssss",
                "dddddddddddddd",
                "..............",
                "wwwwwwwwwwwwww",
                "ssssssssssssss",
                "dddddddddddddd",
                "..............",
                "wwwwwwwwwwwwww",
                "ssssssssssssss",
                "dddddddddddddd");

            Tile("build",
                "...wwi......",
                "..wwiss..ii.",
                "..wiissisdd.",
                "...iiissddd.",
                "....siissdd.",
                ".....syissd.",
                "....yOb.ssd.",
                "...yOb...ds.",
                "..yOb......d",
                ".yOb........",
                "lyb.........",
                "bl..........");

            Tile("log",
                "..yybbbbbbb..",
                ".hwwwhhyyyOb.",
                "hwhhhyyyyyOb.",
                "wiiihhhhhhOb.",
                "wiiihlllllOb.",
                "wiiihyhhhOOb.",
                "wiiihyhhOOOb.",
                "wiiihyyyOOOb.",
                "wiiihyyyOOOb.",
                "hiiihOOOOObb.",
                ".ybbbbbbbbbll",
                ".wwwwwwhhrvrb",
                ".hhhhhhhhrvrb",
                ".bbbbbbbbr.rb");

            Tile("recall",
                ".....hyyyyy..",
                "...hwwhyyyOO.",
                "..hwh......O.",
                ".hwh........O",
                ".hhy........O",
                "hhy.........b",
                "hhy..........",
                "hhy..........",
                "hhhy.........",
                ".hhy........y",
                ".hhhy......yy",
                "..yhhhhhhhyhO",
                "..yhhyyyyyyOO",
                "..yyyyyOOOOOO");

            // A lit button with a full-width dark seam, readable even when the
            // tutorial's small mouse is drawn over bright terrain.
            Tile("click_left",
                "..hhh#iii..",
                ".hyyy#sssi.",
                "hyyyy#ddddd",
                "hyyyy#ddddd",
                "yyyyy#ddddd",
                "OOOOO#ddddd",
                "###########",
                "wiiiiiiiiis",
                "wiiiiiiiiis",
                "wiiiiiiiiis",
                "isiiiiiiiss",
                ".issssssss.",
                "..issssss..",
                "...ddddd...");

            Tile("observe",
                "....######....",
                "..##iissii##..",
                ".#wwsBBBBsww#.",
                "#wwwBw###Bwww#",
                "wwwwB####Bwwww",
                "#iiisB##Bsiii#",
                ".#siissssiis#.",
                "..##ssisss##..",
                "....######....");

            Tile("supplies",
                ".yyyyyyyyyyyy.",
                "hhObbbbbbbbOhh",
                "hyObOOOOOObOyh",
                "yybbhhhhhbbbOy",
                "##uuyy#yyuu##u",
                "hybbOy#yObbOyh",
                "yObbbOOObbbbOy",
                "yObOOOOOOOObOy",
                "yObbbbbbbbbbOy",
                ".OOOOOOOOOOOO.");

            Tile("eye_off",
                "pr............",
                ".rr.......ss..",
                "..rr....iwwwis",
                "..irr..iw...wd",
                ".iw.rr..i....s",
                "iw...rrsd....s",
                "i...ssrrd...sd",
                "is...ddrr..sd.",
                ".sis....rrsd..",
                "..ssiiiiirr...",
                "....ddddd.rr..",
                "...........rv.");

            // Four corners at the same dot size as the adjacent map actions.
            Tile("fit",
                "wwwww....wwwww",
                "wiiii....iiiiw",
                "wi..........iw",
                "wi..........iw",
                "wi..........iw",
                "..............",
                "..............",
                "..............",
                "..............",
                "is..........si",
                "is..........si",
                "is..........si",
                "issss....ssssi",
                "sssss....sssss");

            PaintRelics(Tile);
            sheet = new Texture2D(Width, Size * Rows, TextureFormat.RGBA32, false)
            {
                name = "MineIcons",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            sheet.SetPixels32(pixels);
            sheet.Apply(false, true);
            icons.Clear();
            for (int i = 0; i < names.Count; i++)
            {
                Rect rect = new Rect(i % Columns * Size, i / Columns * Size, Size, Size);
                Sprite sprite = Sprite.Create(sheet, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sprite.name = names[i];
                icons.Add(names[i], sprite);
            }
            icons.Add("mine_speed", icons["dig_speed"]);
        }
    }
}
