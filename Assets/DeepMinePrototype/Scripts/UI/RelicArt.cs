namespace DeepMine
{
    // These use the same palette, 16px grid and outer contour as the mining tools.
    public static partial class MineIcons
    {
        private delegate void TilePainter(string key, params string[] rows);

        private static void PaintRelics(TilePainter tile)
        {
            // Quartz seed
            tile("relic_0",
                "......wi......",
                ".....wwis.....",
                "....iwmwis....",
                "...iwwmmds....",
                "..swwimmsd....",
                "..swiimggd.gg.",
                "..siimsGd.gmmg",
                "...dssGd.mggGG",
                ".mg.ddd.ggGG..",
                ".mmg.G.gg.....",
                "..gggGGG......",
                "....Ggg.......",
                "....GG........");

            // Leather strap
            tile("relic_1",
                "...bOOOOOOb..",
                "..OhybbbbyOb.",
                ".Oybl....bObl",
                ".OOb......Obl",
                ".Obl......Obl",
                ".Obl......Obl",
                "..Obl....Obl.",
                "...Obl..Obl..",
                "....OblObl...",
                "...hyyyyO....",
                "...yObl.O....",
                "...yOOyyO....",
                "...blb..l....",
                "...l.l.......");

            // Copper feather
            tile("relic_2",
                ".........pppO",
                ".......pphhOb",
                "......phhhObb",
                "....pphhhOOb.",
                "...pphhhO..bb",
                "...phhhOObbb.",
                "..pyhhOObbl..",
                ".pyhhO..bl...",
                ".pyyOObbl....",
                "..yOObll.....",
                ".yyObb.......",
                ".ybb.........",
                "yb...........",
                "b............");

            // Cartwheel
            tile("relic_3",
                "....hyOOOb....",
                "..hhyOOObbbb..",
                ".hybb#yObblbl.",
                ".hyOb.yb..Obl.",
                "hhb.Obyb.bO.bl",
                "hOb..syyd...bl",
                "yyOOOOwiyOOObl",
                "yObbbbsydbbbbl",
                "OO..bOObOb..bl",
                "bOb.O.yb.Ob.bl",
                ".bOb..yb..Obl.",
                ".blObbyybbbl..",
                "..blOObbbbl...",
                "....bllll.....");

            // Grappling hook
            tile("relic_4",
                "......iii....",
                ".....iwisd...",
                "..ii.d#gsd.ii",
                ".iws..gG..swi",
                "iwss..gG..ssi",
                "iwdds.gG.sddi",
                "is...sgGs...s",
                "is...sisd...s",
                ".ssiwiiiwiss.",
                "..dddsiiddd..",
                ".....hyyO....",
                ".....bOOb....",
                ".....hyyO....",
                "......bb.....");

            // Clockwork hammer
            tile("relic_5",
                "..y....O....",
                ".iyyOOyyOO..",
                "iwssyOOyyssd",
                "iwdyywwyyssd",
                "isdOwybyOddd",
                ".ddyyyyObbd.",
                "..b..OOb....",
                ".....yyb....",
                "....iyb.....",
                "...syb......",
                "..syb.......",
                ".iyb........",
                "iyb.........",
                "dd..........");

            // Honey jar
            tile("relic_6",
                "....hyyyyh...",
                "...yOObbbOb..",
                "....bllllb...",
                "...wwiiiiis..",
                "..whhhyyyyys.",
                ".iwyOOOOOOyyb",
                ".iwyOyhyOyyyb",
                ".iwOObyyyyOOb",
                ".iyObhyyhObbb",
                ".iyObyyyyObbb",
                ".sOObbOObbbbl",
                "..sbbbbbbbbl.",
                "...dssddddd..");

            // Silver bell
            tile("relic_7",
                ".....hyy......",
                ".....y.O......",
                "....iwiiis....",
                "...iwwwiiss...",
                "..iwwwwiissd..",
                "..iwiiwiissd..",
                "..iwiiwiissd..",
                "..iwmiigissd..",
                "..iwmgggsssd..",
                ".iwwwwiiiissd.",
                "iwwwwiiiiisssd",
                "dssssssddddddd",
                ".....hyO......",
                "......b.......");

            // Amber compass
            tile("relic_8",
                ".....hyyO....",
                "....hy..yb...",
                "...hhhhyyyy..",
                "..hwyOOOyyOb.",
                ".hyOdaaadpObb",
                ".hydaaarraabb",
                ".yOdaahrraaOb",
                ".yOaaahyaaaOb",
                ".yOaaiwaaaddb",
                ".OOaiiaaaadbb",
                ".bOidaaaddbb.",
                "..bOOyyyyOb..",
                "...bbOOObb...",
                ".....bbb.....");

            // Gold scales
            tile("relic_9",
                "......hw......",
                ".....hyyO.....",
                ".yyyyhyyOyyyO.",
                ".hhbbbOObbbOO.",
                ".hb...yb...yb.",
                ".hb...yb...yb.",
                "h..b..yb..y..b",
                "h..b..yb..y..b",
                "hyyO..yb..yyyO",
                ".OO...yb...OO.",
                ".....hyyO.....",
                "....hyyyyO....",
                "...hyyyyyyO...",
                "...bbbbbbbb...");

            // Pinwheel
            tile("relic_10",
                ".mmmmm......",
                "..wmmmg...hp",
                "...immg..hpr",
                "....img.hppr",
                ".....igpprrv",
                "....sshyrrrv",
                "...issOi....",
                "..iisdOsi...",
                ".iiisbdssi..",
                ".iissybsssi.",
                ".isd.yb.....",
                "....hyb.....",
                "....Ob......");

            // Twin ant seal
            tile("relic_11",
                "....hyyyyO....",
                "..hhyyyyyOOO..",
                ".hyybvvvvbbOb.",
                ".yyvpvppvpvOb.",
                "hybvvwvvwvvvOb",
                "hyvpwwvvwwpvOb",
                "hyvvpvpvpvvvOb",
                "yyvwwvppvwwvOb",
                "yOvwwpvvpwwvbb",
                "OObvvppppvvbbl",
                ".ObvvvvvvvOOb.",
                ".bOObbbbbObbl.",
                "..bbOOOObbbl..",
                "....blllll....");

            // Hourglass
            tile("relic_12",
                "hwhyyyyyyyyO",
                "yOOOOOOOOOOb",
                ".is......sd.",
                ".isyyyyyysd.",
                "..isyyyysd..",
                "...isyysd...",
                "....iysd....",
                "....iysd....",
                "...isy.sd...",
                "..is.y..sd..",
                ".is.hyy..sd.",
                ".ishyyyyysd.",
                "hwhyyyyyyyyO",
                "yOOOOOOOOOOb");

            // Ember crystal
            tile("relic_13",
                "......p......",
                ".....phh.....",
                ".....phyO....",
                "....pphyOr...",
                "..p.pphyOr...",
                "..pphhyOOr..r",
                ".phhhyyyOrrrv",
                ".phwhyyObrrrv",
                "phwwhhyObrrrv",
                "phwhhyOObrrvv",
                "phhhyyObbrvv.",
                ".pyyOObbrvv..",
                "..OObbbrvv...",
                "....vvvv.....");

            // Coral lunchbox
            tile("relic_14",
                "....hhhhhh....",
                "...hyObbbyO...",
                "..prrrrrrrrp..",
                ".pppppppppppr.",
                "phhhhhhhhhhppr",
                "ppprrhyyrrrprv",
                "pprrrhyOrrrrrv",
                "vvvbbOObbbbvvv",
                ".ppprhyOrrrvv.",
                ".prrrhyOrrrvv.",
                ".prrrhyOrrrvv.",
                ".rrrrhyOrrrvv.",
                "..vvvvvvvvvv..");

            // Lapis boots
            tile("relic_15",
                "..hyyyy.iyyyO",
                "..yOOOb.OBBBd",
                "..iBBBd.iBBBd",
                "..iBBdd.iBBdd",
                "..iBBdd.iBBdd",
                "..iBBdd.iBBdd",
                "..hyOOb.hyOOb",
                ".iiBBd.iiBBdd",
                "iiBBBdiwiBBdd",
                "iBBBddiiBBBdd",
                "yyyyOOhhyyyOO",
                "bbbblbbbbbbbl");

            // Giant pouch
            tile("relic_16",
                "..yO..bb..yO..",
                "..hhyOyyhyOb..",
                "...OObbbbOb...",
                "....mgggGG....",
                "...hyyyOOOb...",
                "..hhyOOyOObb..",
                ".hhyOOwiyOObb.",
                ".hwyOwhyyOObb.",
                "hwyOOiyyOOObbl",
                "hyOOOyOObbbbbl",
                "yyOOOOObbbbbbl",
                ".ObOOObbbbbbl.",
                "..bbbbbbbbbl..",
                "....llllll....");

            // Obsidian awl
            tile("relic_17",
                "...........iP",
                "..........iPV",
                ".........iPVd",
                "........iPVad",
                ".......iPVaa.",
                "......iPVaad.",
                ".....iPVaad..",
                "....yPVaad...",
                "...yhyyad....",
                "..VyhyyO.....",
                ".PVVOOb......",
                "PVVa.........",
                "VVa..........",
                "aa...........");

            // Dawn star
            tile("relic_18",
                "......w......",
                ".....hwh.....",
                "..P..hwh..P..",
                ".....hwh.....",
                "....hywhy....",
                ".hhhyhwhyhhh.",
                "wwwwwwwwwwwww",
                ".yyyhhwhyOyy.",
                "....yhwhy....",
                ".....yhy.....",
                "..P..yhy..P..",
                ".....yhy.....",
                "......h......");

            // Heart of the oilfield
            tile("relic_19",
                "......i.......",
                ".....iP.......",
                "...hhhVVhyy...",
                "..hyVaVVaaOO..",
                ".hyVaaaaaaaOb.",
                ".hyawPaaPPaOb.",
                "hyawwwPppPPaOb",
                "hyaPPppprrVaOb",
                "hyVaPpprrVaaOb",
                ".yVaaPrvVaaOb.",
                ".OyVaaVVaaaOb.",
                "..OOyaaaaOO...",
                "....byyOOb....",
                "......b.......");

            // Book
            tile("relic_book",
                "..hyOOOOOOOO..",
                ".hwwiisssssO..",
                ".hyOOOOOOOOOOb",
                ".hyOlllhlllyOb",
                ".hyOllhhhllyOb",
                ".hyOlhwihhlyOb",
                ".hyOllhihllyOb",
                ".hyOlllylllyOb",
                ".hyOlllllllyOb",
                ".hyOyyyyyyyyOb",
                ".hyObbbbbbbbbl",
                ".wwwwiiiiisssO",
                ".hhyOOrvOOOObl",
                ".....rv.......");

            // Soil
            tile("relic_soil",
                "..Ob.....b....",
                "..b...O..b....",
                "....bOO..O.bb.",
                "..OObbblObbbb.",
                ".OObblbblbbblb",
                "bblbllullllulb",
                "lllluullulluul",
                ".lluulll....l.");

            // Glint
            tile("relic_glint",
                "...w...",
                "...w...",
                "..whw..",
                "wwhhhhh",
                "..whw..",
                "...w...",
                "...w...");
        }
    }
}
