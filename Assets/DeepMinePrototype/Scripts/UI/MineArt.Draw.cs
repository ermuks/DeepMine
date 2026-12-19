using UnityEngine;

namespace DeepMine
{
    internal static partial class MineArt
    {
        private const int CrateInk = 0x170f21;
        private static readonly Sprite[,] parcelIcons = new Sprite[SupplyCatalog.Count,5];
        private static readonly Sprite[,] parcels = new Sprite[8,2];
        private static Sprite depot;

        // Hand-drawn pixels, top row first. Dots are transparent. A small
        // local palette keeps metal glints, crumbs and fruit seeds distinct
        // without sub-pixel geometry when the same art appears in a tiny slot.
        private static void SupplyIcon(Grid g, int[] palette, params string[] rows)
        {
            int width = 0;
            foreach (string row in rows) width = Mathf.Max(width,row.Length);
            int left = (24-width)/2, top = (24-rows.Length)/2;
            for (int pass=0;pass<2;pass++)
            for (int y=0;y<rows.Length;y++)
            for (int x=0;x<rows[y].Length;x++)
            {
                char c = rows[y][x];
                if (c=='.') continue;
                if (pass==0)
                {
                    g.Box(left+x-1,top+y,3,1,CrateInk);
                    g.Box(left+x,top+y-1,1,3,CrateInk);
                }
                else g.Dot(left+x,top+y,palette[c<='9' ? c-'1' : c-'A'+9]);
            }
        }

        // Small stepped metal seals echo the insignia on the miners' hats.
        // Keep the 24-dot canvas and share the undecorated art for dense lists.
        private static readonly string[][] Seal =
        {
            null,null,
            new[]{ "....##.", "...#*+#", "..#*++#", ".#*++#.", "#*++#..", "#++#...", ".##...." },
            new[]{ "...##.#", "..#*##*", ".#*##*+", "#*##*+#", "*##*+#.", "##*+#..", ".###..." },
            new[]{ "...#...", "..#+#..", ".#**+#.", "#**+*+#", ".#+++#.", "..#+#..", "...#..." },
            new[]{ "...#...", "#.#*#.#", "*#***#*", "+*+++*+", "#+++++#", "#*****#", ".#####." }
        };

        private static void StampSupply(Grid g,int item,int stars)
        {
            // Tuck the seal against the object's contour, including diagonal
            // screws and narrow crystals. The primary silhouette remains bare.
            int x=item switch {19 or 21 => 9, 23 => 13, 3 => 14, 1 => 15, _ => 16};
            var stamp=Seal[stars];
            for(int pass=0;pass<2;pass++)
            for(int y=0;y<stamp.Length;y++)
            for(int j=0;j<stamp[y].Length;j++)
            {
                char c=stamp[y][j];
                if(c=='.') continue;
                if(pass==0)
                {
                    g.Box(x+j-1,16+y,3,1,CrateInk);
                    g.Box(x+j,15+y,1,3,CrateInk);
                }
                else g.Dot(x+j,16+y,c=='#' ? RankMetal.Shade[stars] :
                    c=='+' ? RankMetal.Body[stars] : RankMetal.Light[stars]);
            }
        }

        internal static Sprite DrawItem(int item,int stars=1)
        {
            if ((uint)item>=SupplyCatalog.Count) return null;
            stars=Mathf.Clamp(stars,1,5);
            if (parcelIcons[item,stars-1]!=null) return parcelIcons[item,stars-1];
            var g = new Grid(24,24);
            switch (item)
            {
                case 0: // Bread
                    SupplyIcon(g,new[]{ 0x853939, 0xc15b2d, 0xf28f31, 0xffbd54, 0xffe994, 0xfff4cc, 0xa44c32 },
                        "........3333333", ".....334445555543", "...3344544453333433",
                        "..344443344443333343", ".3445533344444333333", ".34553333333322223332",
                        "344533333332777772232", "344333333327655556723", "343333333276666555572",
                        "333333332766566655572", "333323332765665655572", "233222222755555555472",
                        "222222221755545455471", "122222211755555544471", ".11221111744444443371",
                        "...11111127777777721", ".....11111122222211", "........111111111");
                    break;
                case 1: // Watermelon
                    SupplyIcon(g,new[]{ 0x1c574b, 0x3f9e55, 0x8dda61, 0xd9f58d, 0xfff9bf, 0xc2304d, 0xf75354, 0xff8371, 0x381933 },
                        "........776", ".......78876", "......7887776",
                        ".....788777776", "....78877779776", "...7887977797776",
                        "..788779777777776", ".78877777797777976", "7887779777977779766",
                        "6877779777777666554", "5677777766666554433", "4566776655555443332",
                        "2455665544433332211", ".23455443332222111", ".122333322221111",
                        "...122221111", ".....111");
                    break;
                case 2: // Melon
                    SupplyIcon(g,new[]{ 0x295949, 0x4c8c48, 0x70b253, 0xa6d858, 0xdcf787, 0xfefaca, 0x965331 },
                        ".......55", "......23324..44", ".....21..2343334",
                        ".........22...21", "..........1", "......24444543",
                        "....344556655543", "...35544355444542", "..3554643346443452",
                        "..3546664466464452", ".255455455544555432", ".254444455444445432",
                        ".245444544544453532", ".245455544445443532", ".234544455554333431",
                        "..2354444544333431", "..2235534335433421", "...12344433344321",
                        "....122343443321", "......11222211");
                    break;
                case 3: // Strawberry
                    SupplyIcon(g,new[]{ 0x881d47, 0xc3274c, 0xef3942, 0xfe6952, 0xff9d73, 0xfff2ab, 0x2e5941, 0x469b48, 0x89d34a, 0xc9f76c },
                        ".........98", "........988", "...899..98...899",
                        "....8A9888889A7", "..23489999888732", ".3456789988774322",
                        "345554879787433322", "345554377787333322", "345443337733333621",
                        "344433633336333321", ".34333333333332321", ".3363333363333221",
                        "..333363333362221", "..23333333332221", "...233333632221",
                        "....2363322221", ".....22332221", "......122211",
                        "........11");
                    break;
                case 4: // Chocolate
                    SupplyIcon(g,new[]{ 0x43213a, 0x712f32, 0xa74b32, 0xce7442, 0xfebd70, 0xfff3c4, 0xb4dbdc, 0x6382aa, 0x922749, 0xd34b56, 0xf7745b },
                        ".....444443444443", "....4555434555432", "....4333214333212",
                        "....4333214333212", "...32222112222112", "...1111111111111",
                        "...4555434555432", "...4333214333212", "..43332143332112",
                        "..7222211222211", ".76771111111667", ".76666711666678",
                        "B77666676677788", "BA7776667788889", "BAAA8778888AAA9",
                        ".AAAB888AAAAAA9", ".BAABAAAAAAA999", ".BAAAAAAAAA999",
                        ".AAAAAAA999999", "..99999999999");
                    break;
                case 5: // Cookie
                    SupplyIcon(g,new[]{ 0x703034, 0x9b4931, 0xd47a37, 0xf5ab4d, 0xffd974, 0xffeca7, 0x3d1a29, 0x56212e, 0x9f5236 },
                        "......55555544", "....554444454443", "...54544884444453",
                        "..5444477844534443", ".544544477443384433", ".544884444434782443",
                        "54477844454447844332", "54477443344444434332", "54444444444888444332",
                        "44443445447778443332", ".448844444778444332", ".437778444444448332",
                        "..3378445444347832", "..3344444884443322", "...23344477443332",
                        "....2233333333221", "......222222221", "........11111");
                    break;
                case 6: // Spinach tin
                    SupplyIcon(g,new[]{ 0x35425b, 0x638898, 0xa4c4be, 0xe2f4dc, 0xfffff6, 0x134f4a, 0x2d8553, 0x6ac151, 0xc3f768, 0xf0cf55, 0x97623c },
                        "...3334444443333", "..455555544444443", "..422333332222223",
                        "..333444443333222", "...1222222222221", "...6899999998876",
                        "...6877777777876", "...6899977799976", "...6898997986976",
                        "...6886898968776", "...6876669866776", "...6877699767776",
                        "...6876896767776", "...6876977767776", "...A8888888887B6",
                        "...BAAAAAAAAAAB6", "...1BBBBBBBBBBB1", "..345554444433332",
                        "..233333333332221", "...1111111111111");
                    break;
                case 7: // Rice ball
                    SupplyIcon(g,new[]{ 0x6f7395, 0xa1b4c9, 0xc0d4dd, 0xe7f1ee, 0xfff9ea, 0x172138, 0x1b3b47, 0x37615b, 0x558762 },
                        "........4444", ".......455554", "......45555554",
                        "......55545554", ".....4555555554", "....455554545554",
                        "....555555555554", "...45554555555554", "...55555555455554",
                        "..4555555555554443", "..5554455554555443", ".455555557777755443",
                        ".555555587887775443", "45545554877777644432", "45544444878777644332",
                        "34444443877767643321", ".333333287676762221", "..2222117776666111",
                        "........6666666");
                    break;
                case 8: // Milk
                    SupplyIcon(g,new[]{ 0x393f67, 0x597caa, 0x8fc4dd, 0xc9e5e4, 0xfffcee, 0xb6384d, 0xfe8056, 0xffcd73 },
                        ".....667777766", "....67788777666", "....66666666666",
                        ".....122222221", ".....345555442", ".....355455442",
                        "....34555555442", "...3455555555442", "..345354444445442",
                        "..355445555555442", "..355555555555442", "..334333333333322",
                        "..234333353333321", "..234333555333321", "..234335555533321",
                        "..234335555533321", "..234333444333321", "..233333333333221",
                        "..355555555554432", "..345544444444432", "...2333333333221",
                        ".....111111111");
                    break;
                case 9: // Honey
                    SupplyIcon(g,new[]{ 0x813336, 0xb4532d, 0xe7861c, 0xffb431, 0xffe05a, 0xfff8a7, 0x358793, 0x7ab8b1, 0xbaebda, 0x83513e, 0xc98a4a, 0xe9bf73 },
                        ".....BBBBBBBBB", "...BCCCCCBBCCBBA", "...BBAAABBBBBBAA",
                        "...AABBBBBBAAABA", "....AAAAAABBBAA", "...5889999BBB885",
                        "..584555543BBBB844", "..8433344333343437", ".894455554454334487",
                        ".895745554554333487", ".895455333333333487", ".885433335533333477",
                        ".874433355553332477", ".874433556655332477", ".873332555555322477",
                        ".877332255552222478", ".873332225522222378", ".882333223321112278",
                        "..7822222111111277", "...78888887888877", ".....7777777777");
                    break;
                case 10: // Sandwich
                    SupplyIcon(g,new[]{ 0x964435, 0xd67d30, 0xf3a243, 0xffe278, 0xfff3af, 0xc63354, 0xf76f67, 0x328449, 0x91c452, 0xd2e858 },
                        ".............33333", "..........334445543", ".......334455555543",
                        "....334455555554543", "..334455555455555543", "34455555555555555543",
                        "45555545555544444443", ".3444444444433333228", ".22333333332222899A8",
                        ".889A888889A899A988", ".89AAAA9AA9AA899877", ".677778899888776676",
                        ".667467777677664443", ".344446666665444432", ".223344545433333321",
                        "..1123333332222211", "....1122222111");
                    break;
                case 11: // Lunch tin
                    SupplyIcon(g,new[]{ 0x343356, 0x585680, 0x8b8aba, 0xcdd6de, 0xfffbe8, 0xd84345, 0xfb8150, 0xfec549, 0x448651, 0x9bd961, 0xc18b5a },
                        "...33333333333333", "..3444444444444443", ".342222222822222243",
                        ".321111111821111123", ".3245555448119A9123", ".325545554819AA9823",
                        ".32556655481A991823", ".325566554811111123", ".325555554817778823",
                        ".324454554818667823", ".324555544811111123", ".342222222822222243",
                        ".243334444444433342", ".222233333333332222", ".211111188881111112",
                        ".266666787787666662", ".166666788887666661", ".11111111111111111");
                    break;
                case 12: // Iron scrap
                    SupplyIcon(g,new[]{ 0x332f49, 0x4c536b, 0x65778c, 0x89a1b5, 0xc7dce0, 0xf4fcf0 },
                        ".............55", ".........5555464", ".......5644445444",
                        ".......65234453443", ".......63233453344", "..54...42233343333",
                        ".64544.3222344333", ".5423452222223323", "65423444221111222",
                        "643223344211..11355", "6322223331...5544445", ".53222221...65443454",
                        ".42222211...54333443", ".3221111....43222343", "..11.........3322222",
                        "..............22111");
                    break;
                case 13: // Copper wire
                    SupplyIcon(g,new[]{ 0x642c37, 0x9d4030, 0xcb5e32, 0xf3893c, 0xffb95d, 0xffe4a1, 0x3a3653, 0x615476, 0x978996, 0xc4b2ab },
                        "....8999AAA9988", "..89AAAAAAAAAA98", ".7A99988778899987",
                        ".7899999999999887", ".2778889999888772", "..22444555544422",
                        "..35433444555422", "..45554333333432", "..34344555544432",
                        "..24433445555532", "..35554433344432", "..34334555543322",
                        "..2443344455543233", "..35563333333433.3", ".A999344444443998343",
                        ".799AAA9999AAA887..34", ".7788999999988777...4", "...777788887777.....5");
                    break;
                case 14: // Gold nuggets
                    SupplyIcon(g,new[]{ 0x7f412c, 0xaf5c26, 0xd47d1f, 0xfbae25, 0xffd453, 0xfff590, 0xfffef2 },
                        "..........7", ".........767", "..7....7667667",
                        ".........767", ".......55.7....55", ".....565464..56444",
                        "...56555544.6654332", "..765445543446343432", ".6544344554534333332",
                        ".5432444466433323221", "4322333344433332211", "43222223333332221",
                        ".33222222222111..56", "..221112221....56444", ".....1111.....654342",
                        "..............433321", "...6644........2221", "...4321");
                    break;
                case 15: // Polishing compound
                    SupplyIcon(g,new[]{ 0x34344f, 0x6c719a, 0x9aa8c2, 0xdaf4f1, 0xfff9e1, 0x57255c, 0x98427c, 0xd0699b, 0xffadc1, 0xf8bd54, 0xfff584 },
                        "........222222", "........344443", ".......34444432",
                        ".......34444432", ".......23233321", ".....133333333211",
                        ".....744444444433", "......3367777221", ".....689888887776",
                        "....68998888887776", "...789887777777776", "...7888777B7777776",
                        "...AA8777BBB7777AA", "...A9777BB5BB777AA", "...888777BBB777766",
                        "...7887777B7777766", "...789877777777766", "...788876666666666",
                        "...344443333333332", "....1111111111111");
                    break;
                case 16: // Quartz cluster
                    SupplyIcon(g,new[]{ 0x45436d, 0x69699a, 0x959cd1, 0xb3c4e5, 0xe1edf2, 0xfffaf8, 0xf9dbb7, 0xb88267 },
                        "..........5", ".........565", "........56454",
                        ".......564454", ".....5.6654553", "....6565644553",
                        "...56645434553..5", "..564455434553.565", "..65445443445356653",
                        "..65345443445365453", "..45433443434365353", "...4533443433465353",
                        ".56.344443433465352", ".645434332333453332", ".54543343223343322",
                        "..5453322122333222", "..344222122233211", "...3322212233221",
                        "....22111122111");
                    break;
                case 17: // Steel plate
                    SupplyIcon(g,new[]{ 0x24263d, 0x3c435d, 0x586b86, 0x7994a9, 0x96b9c6, 0xbfd9e3, 0xeef2ef },
                        "...6777777776666", "..765555555544443", ".76522255554422243",
                        "7652672555442672443", "6552225554442224432", "6555555544444444432",
                        "6555555444444444332", "6555554444444443332", "6555544444444433332",
                        "6555444444444333332", "6554444444443333332", "6544444444433333332",
                        "6544444444333333332", "6542224444332223332", "6442672433332672332",
                        ".432223333332223332", "..43333333333333321", "...322222222222211",
                        "....111111111111");
                    break;
                case 18: // Gear
                    SupplyIcon(g,new[]{ 0x743133, 0xb35429, 0xe78029, 0xffab32, 0xffd763, 0xfff4a8 },
                        "........45554", "........45554", "...54..3444443..54",
                        "..56543444444345543", "..45544444444454432", "...444455555444332",
                        "...445553333544432", "..34553211123544332", "45545321.....25443332",
                        "5554531.......5443332", "5554531.......5443332", "4444531.......5443322",
                        "3334432......25432221", "..334422....2543322", "...344443225543332",
                        "...444444444433332", "..44533444443333332", "..34323333333323222",
                        "...22..3333332..21", "........32222", "........22222");
                    break;
                case 19: // Silver bolt
                    SupplyIcon(g,new[]{ 0x30304d, 0x515979, 0x717f9c, 0xa4bacd, 0xd4e5ef, 0xf8fffa },
                        "............55555", "...........5655444", "..........565442243",
                        ".........56544211443", ".........55442114432", ".........44421144332",
                        "........543114443332", ".......524555443332", "......534233443332",
                        ".....542532233332", "....534253322332", "...543253322.22",
                        "..534253322", ".543253322", "543253322",
                        "53253322", ".345322", "..3221",
                        "...11");
                    break;
                case 20: // Leather strap
                    SupplyIcon(g,new[]{ 0x452031, 0x713134, 0x974038, 0xbb5738, 0xdd8143, 0xf4af64, 0xffdc78, 0x985a32 },
                        "........4444444", ".....456666655554", "...456655444444554",
                        "..56544333222334454", ".6543321111112233454", ".543321..33332123345",
                        "643321.3456554312344", "543221.5433344312344", "54322..43..334312344",
                        "54322..43..334312333", ".43322.43443321.2333", ".5433221111111..2332",
                        "..54333222222..33322", "...5454444443343322", "....75555555454332",
                        "....7766644443322", "....87..78433221", "....87..7844321",
                        "....8777783444", ".....8888.22334", "............122");
                    break;
                case 21: // Crystal shard
                    SupplyIcon(g,new[]{ 0x313470, 0x344f9c, 0x237bc0, 0x2dbae2, 0x66ebfa, 0xb8ffff, 0xf8ffed },
                        ".................5", "...............555", ".............655544",
                        "...........66555434", "..........655554433", "........65555544333",
                        ".......765555544333", ".......65455544323", "......654455443323",
                        "......65445544323", ".....654445443323", ".....65445443323",
                        "....654445443323", "....65445443323", "...65444543222",
                        "...6544443221", "..6555433221", "..55443221",
                        ".5443321", ".43321", ".321");
                    break;
                case 22: // Alloy ingot
                    SupplyIcon(g,new[]{ 0x29364b, 0x464f6e, 0x5c7692, 0x7ea8b8, 0xa2cfce, 0xcdf2df, 0xfffbd4, 0xad6328, 0xf6ba54 },
                        "......66666666666666", ".....6766655566666553", "....676665566666655332",
                        "...6666666666666653332", "...6444444444444433222", "...5433445934454332222",
                        "...433333393333332221", "...43333338333333221", "...2111111111111111",
                        "...666666666666666", "..67665566666665553", ".6766556666666553332",
                        "66666666666665533332", "64444444444444333222", "54333449344443332222",
                        "4333333933333322222", "433333383333332222", "21111111111111111");
                    break;
                case 23: // Precision gauge
                    SupplyIcon(g,new[]{ 0x303556, 0x515e7f, 0x788ca7, 0xabced8, 0xe4f2e9, 0xfffed9, 0xb95f32, 0xffac37, 0xffd96d, 0xa3373b, 0xf7754f },
                        ".33", ".433.....33", ".4533....43",
                        ".455333..43", ".4545553343", ".44454444433333333",
                        "45545444888884454453", "455445478999987454433", "433333785555589733332",
                        ".444347855665AB73443", ".44434785566A5872111", ".433337855AA55872",
                        ".431..7855A555872", ".431..27855558721", ".431...278888721",
                        ".431....2777721", ".31......43211", ".31......432",
                        ".1.......32");
                    break;
            }
            if(stars>1) StampSupply(g,item,stars);
            return parcelIcons[item,stars-1]=g.Sprite("Mine supply "+item+" star "+stars,0);
        }

        // Each case has a distinct lid, silhouette, and stamped brass clasp.
        // The feet and latch stay registered between open and closed frames.
        private static readonly int[,] caseTones = {
            // shadow, panel, lip, band, band shade, enamel
            {0x582735,0x984328,0xe9873d,0xd1a47b,0x835554,0xffcc67},
            {0x412239,0x824137,0xca6a40,0xb2c9db,0x586283,0xf6913c},
            {0x153641,0x235f60,0x4cb088,0xfabb54,0xa25434,0x70f4ae},
            {0x202855,0x324e91,0x5e90d3,0xe0efff,0x6d82b0,0x53eff2},
            {0x421959,0x722381,0xbe54b4,0xffc962,0xb74d56,0xff8df5},
            {0x571f3c,0xa72347,0xef6039,0xffda74,0xba6930,0xff563d},
            {0x712d2b,0xd06a22,0xffb532,0xffef88,0xcb7234,0x47efd8},
            {0x191333,0x26235a,0x5849b0,0xffdc7e,0xa7584c,0x5fedff}
        };

        private static void ParcelSeal(Grid g,int tier,int edge,int jewel)
        {
            const int white=0xfff5ce;
            // Eight simple silhouettes readable at the native 48 pixel width.
            string rows = tier switch
            {
                0 => "..aaaa../.abbbba./.bb..bb./.bb..bb./..b..b../..b..b../..b..b../..bbbb..",
                1 => "..aaaa../.accccc./acbcbbcc/acbbbbcc/ccbbbbcc/ccbbbbcc/.ccbbcc./..cccc..",
                2 => "....aa..../...abbc.../..abbbbc../.abbbbbbc./..cbbbbc../...cbbc.../....cc....",
                3 => "....aa..../aa..ab..aa/ab..ab..ab/ab..ab..ab/.ba.ab.ab./..b.ab.b../...bbbb.../....bb....",
                4 => "..accc../.acba.../acbb..a./acbb.aba/acbb..b./.cbbb..b/..cbbbbc/...cccc.",
                5 => "....aa..../...abbc.../ccccbbcccc/.cbbbbbbc./..cbbbbc../..cbbbbc../.cbbc.cbb./.cc....cc.",
                6 => "..aaaaaa../.abbbbbbc./cbabbaabbc/.cbbbaabc./..cbbbbc../...cbbc.../....cc....",
                _ => "....aa..../aa..cc..aa/cc.abba.cc/cbabbbbaac/cbbbbbbbbc/.cccccccc./.abbaabba./.cccccccc."
            };
            int width=rows.IndexOf('/');
            int x=0,y=0;
            foreach (char c in rows)
            {
                if (c=='/') { ++y; x=0; continue; }
                if (c!='.') g.Dot(24-width/2+x,19+y,c=='a' ? white : c=='b' ? jewel : edge);
                ++x;
            }
        }

        internal static Sprite DrawCrate(int tier,bool open)
        {
            tier=Mathf.Clamp(tier,0,7);
            int pose=open ? 1 : 0;
            if (parcels[tier,pose]!=null) return parcels[tier,pose];
            var g=new Grid(48,36);
            const int ink=CrateInk, white=0xfff4c7;
            int low=caseTones[tier,0], face=caseTones[tier,1], lip=caseTones[tier,2];
            int band=caseTones[tier,3], shade=caseTones[tier,4], enamel=caseTones[tier,5];
            int h=tier==0 ? 11 : tier==1 ? 10 : tier==2 ? 10 : tier<6 ? 8 : 7;
            int top=open ? (tier==7 ? 6 : 3) : h;
            void Edge(int x,int y,int w,int height,int metal,int dark)
            {
                g.Box(x,y,w,height,ink);
                g.Box(x+1,y+1,w-2,height-2,dark);
                g.Box(x+1,y+1,w-2,1,metal);
                g.Box(x+1,y+1,1,height-2,metal);
                g.Dot(x+1,y+1,white);
            }

            // The back of the lid and the side pivots.
            for (int y=top;y<20;y++)
            {
                int row=y-top;
                int bevel = tier==0 ? 0 : tier==1 ? 2 : tier==2 ? 1 : tier<5 ? 4 : 5;
                int cut = Mathf.Max(0,bevel-row);
                if (tier==4 && row==0) cut+=3;
                g.Box(5+cut,y,38-2*cut,1,ink);
                if (row==0) continue;
                int tone = open ? row==1 ? band : row<3 ? shade : low :
                    row==1 ? band : row<=3 ? lip : y<15 ? face : low;
                g.Box(6+cut,y,36-2*cut,1,tone);
                if (row==1) g.Box(8+cut,y,7,1,white);
                if (open && row>1) g.Box(9+cut,y,30-2*cut,1,ink);
            }

            // Girders and fittings. The open lid catches the mine lamp's rim light.
            for (int i=0;i<2;i++)
            {
                int x=i==0 ? 9 : 34;
                Edge(x,top+1,5,19-top,band,shade);
                g.Box(x+2,top+2,2,open?2:3,band);
                g.Dot(x+2,top+2,white);
                g.Dot(x+2,15,ink);
                if (tier>=3)
                {
                    Edge(i==0?4:38,12,6,10,band,shade);
                    g.Box(i==0?6:40,15,2,3,enamel);
                }
                if (tier>=5)
                {
                    // Paired side fins, mirrored on integer samples.
                    int wing=tier==5?7:10;
                    for(int j=0;j<wing;j++)
                    {
                        int left=1+j/2, w=3+j/2;
                        int xx=i==0?left:48-left-w;
                        g.Box(xx,8+j,w,1,ink);
                        if(j>0 && j<wing-1) g.Box(xx+1,8+j,w-2,1,j<3?white:j<6 ? band:shade);
                    }
                    if (tier==7) Edge(i==0?4:39,10,5,6,enamel,lip);
                }
            }
            if (!open)
            {
                g.Box(14,top+3,20,1,lip);
                g.Box(14,top+3,6,1,band);
                g.Box(29,top+3,1,1,band);
                g.Box(14,15,20,1,low);
                g.Box(14,16,20,1,face);
                if (tier>=3)
                {
                    g.Box(16,top+4,2,1,lip);
                    g.Box(30,top+4,2,1,lip);
                }
            }
            if (tier==2 || tier==3) Edge(17,top-2,14,4,band,shade);
            if (tier==4 || tier==6)
            {
                Edge(19,top-1,10,5,band,shade);
                g.Box(21,top,6,2,enamel);
                g.Dot(22,top,white);
            }
            if (tier==7)
            {
                // A three-pointed crown, kept above the hinge in both frames.
                for (int i=0;i<3;i++)
                {
                    int x=15+7*i, y=top-(i==1?5:3);
                    Edge(x,y,4,top+4-y,band,shade);
                    g.Box(x+1,y+1,2,2,i==1?white:enamel);
                }
                Edge(14,top+1,20,5,band,shade);
                g.Box(18,top+2,12,2,band);
                g.Box(22,top+1,4,3,enamel);
                g.Box(23,top+1,2,1,white);
            }

            if (open)
            {
                g.Box(14,top+3,20,1,low);
                g.Box(14,top+4,1,9,face);
                g.Box(33,top+4,1,9,face);
                // Brass hinges catch the light above the case opening.
                g.Box(12,11,5,6,low);
                g.Box(31,11,5,6,low);
                g.Box(13,12,3,5,lip);
                g.Box(32,12,3,5,lip);
                g.Box(15,11,18,5,low);
                g.Box(17,10,14,4,low);
                g.Box(19,9,10,3,low);
                g.Box(17,12,14,3,face);
                g.Box(20,11,8,2,face);
                g.Box(19,12,10,2,lip);
                g.Box(19,14,10,2,band);
            }
            g.Box(5,17,38,16,ink);
            g.Box(7,19,34,12,low);
            g.Box(8,19,32,9,face);
            for(int y=22;y<=27;y+=5)
            {
                g.Box(7,y,34,1,low);
                g.Box(8,y+1,30,1,lip);
            }
            if (tier<2)
            {
                g.Box(15,21,3,1,lip);
                g.Box(27,25,5,1,low);
            }
            if (open)
            {
                // The bright interior is visible between lid and front board.
                g.Box(7,14,34,5,ink);
                g.Box(8,15,32,3,lip);
                g.Box(12,14,24,3,band);
                g.Box(17,13,14,4,white);
                g.Box(20,12,8,1,band);
                g.Dot(16,10,white);
                g.Dot(28,11,white);
                if(tier<7) g.Dot(21,8,band);
                g.Dot(30,8,enamel);
            }
            Edge(4,17,40,4,band,shade);
            Edge(5,29,38,4,lip,low);
            for(int i=0;i<2;i++)
            {
                int x=i==0 ? 8 : 35;
                Edge(x,17,5,16,band,shade);
                g.Box(x+2,20,2,7,tier>=2 ? band : lip);
                g.Box(x+1,32,4,2,ink);
                g.Box(x+1,19,3,1,white);
                g.Dot(x+2,21,ink);
                g.Dot(x+2,29,ink);
                if (tier>=2)
                {
                    g.Box(x+1,23,3,4,low);
                    g.Box(x+2,23,1,3,enamel);
                }
                if (tier>=4)
                {
                    int dx=i==0?13:30;
                    g.Box(dx,21,5,8,low);
                    g.Box(dx,21,5,1,band);
                    g.Box(dx,23,5,1,lip);
                    g.Box(dx+1,25,3,1,lip);
                }
            }
            // Flush lock on the lower crates, faceted boss on the others.
            for (int j=0;j<14;j++)
            {
                int cut=tier<2 ? (j==0||j==13 ? 2 : 1) : Mathf.Max(0,4-Mathf.Min(j,13-j));
                int x=16+cut,y=16+j;
                g.Box(x,y,48-2*x,1,ink);
                if(j==0||j==13) continue;
                g.Box(x+1,y,46-2*x,1, j<=6 ? band : shade);
                if(j>=2&&j<=11) g.Box(x+2,y,44-2*x,1,ink);
            }
            ParcelSeal(g,tier,band,enamel);
            return parcels[tier,pose]=g.Sprite("Mine case "+tier+" "+pose,0);
        }

        // A 6x stage with the case centred at (48,42). Keep the centre
        // quiet for the reward rising out of the lid.
        internal static Sprite DrawDepot()
        {
            if (depot!=null) return depot;
            const int dark=0x150e1f, iron=0x382236, bevel=0x804337, brass=0xcf713a;
            var g=new Grid(96,72);
            g.Box(0,0,96,72,dark);
            for(int y=4;y<52;y+=5)
            for(int x=(y%2==0 ? -6:0);x<96;x+=13)
            {
                int falloff=Mathf.Abs(x+6-48)+Mathf.Abs(y-32)/2;
                int lit=falloff<16?0x59313b:falloff<32?0x442638:0x2e1a2d;
                g.Box(x,y,12,4,lit);
                g.Box(x+1,y,10,1,falloff<26?0x683635:0x392032);
                if (g.Roll(3)==0) g.Box(x+2,y+2,3,1,iron);
            }
            g.Box(0,47,96,6,dark);
            g.Box(0,48,96,2,bevel);
            g.Box(0,50,96,2,0x402230);
            // Overhead rails, slings and a length of copper pipe.
            g.Box(0,2,96,8,dark);
            g.Box(0,3,96,4,iron);
            g.Box(0,6,96,1,bevel);
            g.Box(0,10,96,4,0x572538);
            g.Box(0,10,96,1,0x99432f);
            g.Box(0,11,96,1,brass);
            g.Box(0,14,96,1,dark);
            for (int x=2;x<96;x+=18)
            {
                g.Box(x,8,4,8,dark);
                g.Box(x+1,9,2,6,bevel);
                g.Dot(x+1,11,0xffb75b);
            }
            for (int i=0;i<2;i++)
            {
                int post=i==0?4:85;
                g.Box(post,0,7,54,dark);
                g.Box(post+1,1,5,51,iron);
                g.Box(post+(i==0?4:1),1,2,50,bevel);
                for(int y=4;y<50;y+=16)
                {
                    g.Box(post-1,y,9,5,dark);
                    g.Box(post,y,7,3,0x543143);
                    g.Box(post,y,7,1,0x9f5644);
                    g.Dot(post+2,y+1,0xffbd69);
                }
                // A paired warm work light frames the lid.
                int l=i==0?19:76;
                g.Box(l-1,5,3,14,dark);
                g.Box(l,6,1,12,0x6a3a37);
                g.Box(l-4,17,9,10,dark);
                g.Box(l-3,17,7,9,0xaf5029);
                g.Box(l-2,19,5,6,0xffa530);
                g.Box(l-1,20,3,4,0xfff2ad);
                g.Box(l-5,17,11,3,dark);
                g.Box(l-4,18,9,1,brass);
                g.Box(l-2,27,5,1,0x722e32);
            }
            for(int y=53;y<72;y+=4)
            {
                g.Box(0,y,96,3,0x442431);
                g.Box(0,y,96,1,0x623134);
                for(int x=g.Roll(9);x<96;x+=15+g.Roll(13))
                {
                    g.Box(x,y,1,3,dark);
                    g.Box(x+3,y+2,6,1,iron);
                }
            }
            void Stock(int x,int y)
            {
                g.Box(x,y,17,13,dark);
                g.Box(x+1,y+1,15,10,0x72362d);
                g.Box(x+2,y+2,13,8,0x48212b);
                for(int j=0;j<8;j++)g.Box(x+2+j,y+2+j,3,1,0x814332);
                g.Box(x+1,y+1,15,1,0xb05b36);
                g.Box(x+1,y+10,15,1,bevel);
                foreach (int k in new[]{2,13})
                {
                    g.Box(x+k,y+1,2,10,0x462a36);
                    g.Dot(x+k,y+2,brass);
                    g.Dot(x+k,y+9,brass);
                }
            }
            Stock(3,31); Stock(7,43); Stock(-7,47);
            Stock(77,38); Stock(73,50); Stock(87,45);
            // Raised timber loading platform with pinned metal corner caps.
            g.Box(14,59,68,6,dark);
            for(int j=0;j<8;j++)
            {
                int x=22-j;
                g.Box(x,51+j,96-2*x,1,dark);
                if (j>0) g.Box(x+2,51+j,92-2*x,1,j==1?0xa45639:0x7a3e33);
            }
            g.Box(16,59,64,1,0xe6984e);
            g.Box(16,60,64,3,bevel);
            g.Box(16,62,64,1,0x522433);
            for(int x=18;x<80;x+=18)
            {
                g.Box(x,59,6,5,dark);
                g.Box(x+1,59,4,4,0x694758);
                g.Box(x+1,59,4,1,0xc99067);
                g.Box(x+2,61,2,1,0xffc066);
            }
            g.Box(25,56,46,2,0x40202f);
            g.Box(29,55,38,4,0x271629);
            return depot=g.Sprite("Mine supply depot",0);
        }
    }
}
