using UnityEngine;

namespace DeepMine
{
    /// <summary>
    /// Explicit URP 2D sprite materials. Runtime-created SpriteRenderers must not rely on the pipeline's implicit default
    /// material: in player builds that fallback is unlit, so 2D lights (day/night, cave ambient, headlamps) would be ignored.
    /// </summary>
    public static class RenderMaterials
    {
        public static Material Lit;
        public static Material Unlit;
        private static Material silhouette;

        /// <summary>
        /// Flat cream-white copy of a sprite (shape from the sprite's alpha), unlit so it stays visible in a dark tunnel:
        /// the outline that marks the player's own miner.
        /// </summary>
        public static Material Silhouette
        {
            get
            {
                if (silhouette == null)
                {
                    Shader shader = Resources.Load<Shader>("DeepMineSilhouette");
                    if (shader == null)
                    { return null; }
                    silhouette = new Material(shader);
                    silhouette.color = Color.white;
                }
                return silhouette;
            }
        }

        private static Material solidMask;
        private static bool solidMaskAsked;
        private static Material coverRing;

        /// <summary>Second material of a terrain chunk: marks solid ground in the stencil (null: no such shader, or -dmNoCover).</summary>
        public static Material SolidMask
        {
            get
            {
                if (!solidMaskAsked)
                {
                    solidMaskAsked = true;
                    Shader shader = GameBootstrap.HasArg("-dmNoCover") ? null : Resources.Load<Shader>("DeepMineSolidMask");
                    if (shader != null)
                    {
                        solidMask = new Material(shader);
                        solidMask.name = "SolidMask";
                    }
                }
                return solidMask;
            }
        }

        /// <summary>The bright line around my miner where ground hides it (flat colour from each SpriteRenderer).</summary>
        public static Material CoverRing
        {
            get
            {
                if (coverRing == null)
                {
                    Shader shader = Resources.Load<Shader>("DeepMineCoverRing");
                    if (shader == null)
                    { return null; }
                    coverRing = new Material(shader);
                    coverRing.color = Color.white;
                    coverRing.name = "CoverRing";
                }
                return coverRing;
            }
        }

        /// <summary>
        /// The lit material of the character rigs: Lit, with every texel kept a hard square under rotation and its edges
        /// anti-aliased (Resources/DeepMineCharacterLit.shader). Lit itself when the shader is missing or -dmCharPoint asks
        /// for the old point sampling (before/after pictures).
        /// </summary>
        public static Material CharacterLit;

        public static void Init(DeepMineCatalog catalog)
        {
            Lit = catalog.spriteLitMaterial;
            Unlit = catalog.spriteUnlitMaterial;
            CharacterLit = Lit;
            Shader shader = GameBootstrap.HasArg("-dmCharPoint") ? null : Resources.Load<Shader>("DeepMineCharacterLit");
            if (shader != null && Lit != null)
            {
                CharacterLit = new Material(Lit);
                CharacterLit.shader = shader;
                CharacterLit.name = "CharacterLit";
            }
        }

        public static SpriteRenderer Lit2D(GameObject go)
        {
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            if (Lit != null)
            {
                sr.sharedMaterial = Lit;
            }
            return sr;
        }

        public static void ApplyLit(CharacterVisualRig rig)
        {
            if (CharacterLit == null || rig == null || rig.renderers == null)
            { return; }
            for (int i = 0; i < rig.renderers.Length; i++)
            {
                if (rig.renderers[i] != null)
                {
                    rig.renderers[i].sharedMaterial = CharacterLit;
                }
            }
        }
    }
}
