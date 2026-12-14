using System;
using System.Collections.Generic;
using System.Text;

namespace DeepMine
{
    public sealed class MaterialDef
    {
        public byte Id;
        public string Key;
        public string NameKo;
        public string NameEn;
        public long MassGrams;
        public long SellCents;
        public int Hardness;
        public string[] TexturePaths;
        public string IconPath;
        public bool IsRare;
        public bool IsRock;
        /// <summary>Map tone 0xRRGGBB from the catalog, -1 when it gives none.</summary>
        public int MapRgb = -1;

        public string Name(bool korean)
        {
            return korean ? NameKo : NameEn;
        }
    }

    /// <summary>Material table read from Art/MaterialCatalog.json. Id 0 is Air (no collision, never sellable).</summary>
    public sealed class MaterialDatabase
    {
        public MaterialDef[] ById;
        public int MaxId;
        public long LightestMassGrams = long.MaxValue;
        private readonly Dictionary<string, byte> idsByKey = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        public static MaterialDatabase Build(MaterialCatalogData data, Localization loc)
        {
            MaterialDatabase db = new MaterialDatabase();
            int max = 0;
            for (int i = 0; i < data.materials.Length; i++)
            {
                if (data.materials[i].id > max)
                {
                    max = data.materials[i].id;
                }
            }
            if (max >= WorldConstants.MaxMaterials)
            {
                throw new InvalidOperationException("Material id exceeds byte storage: " + max);
            }
            db.MaxId = max;
            db.ById = new MaterialDef[max + 1];
            db.ById[0] = new MaterialDef { Id = 0, Key = "Air", NameKo = "공기", NameEn = "Air", MassGrams = 0, SellCents = 0, Hardness = 0 };
            for (int i = 0; i < data.materials.Length; i++)
            {
                MaterialEntry e = data.materials[i];
                if (e.id <= 0)
                { continue; }
                MaterialDef d = new MaterialDef();
                d.Id = (byte)e.id;
                d.Key = e.key;
                d.NameKo = string.IsNullOrEmpty(e.displayNameKo) ? e.key : e.displayNameKo;
                string enKey = "material." + e.key;
                d.NameEn = loc != null && loc.Has(enKey) ? EnglishOf(loc, enKey) : SplitCamel(e.key);
                d.MassGrams = Math.Max(1, e.massGramsPerCell);
                d.SellCents = Math.Max(0, e.sellCentsPerCell);
                d.Hardness = Math.Max(1, e.hardnessTier);
                d.TexturePaths = e.textures ?? new string[0];
                d.IconPath = e.icon;
                d.IsRock = e.rock;
                d.IsRare = d.SellCents >= 17500 && !e.rock;
                d.MapRgb = ParseRgb(e.mapColor);
                db.ById[d.Id] = d;
                db.idsByKey[d.Key] = d.Id;
                if (d.MassGrams < db.LightestMassGrams)
                {
                    db.LightestMassGrams = d.MassGrams;
                }
            }
            return db;
        }

        private static string EnglishOf(Localization loc, string key)
        {
            Language prev = loc.Current;
            loc.Current = Language.English;
            string s = loc.T(key);
            loc.Current = prev;
            return s;
        }

        public static string SplitCamel(string s)
        {
            if (string.IsNullOrEmpty(s))
            { return s; }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1]))
                {
                    sb.Append(' ');
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public MaterialDef Get(byte id)
        {
            if (id >= ById.Length)
            { return null; }
            return ById[id];
        }

        private static int ParseRgb(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            { return -1; }
            string h = hex[0] == '#' ? hex.Substring(1) : hex;
            int v;
            if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v))
            { return -1; }
            return v;
        }

        public byte IdOf(string key)
        {
            byte id;
            if (key != null && idsByKey.TryGetValue(key, out id))
            { return id; }
            throw new KeyNotFoundException("Unknown material key: " + key);
        }

        public bool TryIdOf(string key, out byte id)
        {
            return idsByKey.TryGetValue(key ?? string.Empty, out id);
        }

        public int Count
        {
            get { return ById.Length; }
        }
    }
}
