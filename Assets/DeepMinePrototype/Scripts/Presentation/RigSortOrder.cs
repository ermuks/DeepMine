namespace DeepMine
{
    /// <summary>
    /// Order in Layer of every character part, inside the character's own Sorting Group. Planes are thousands apart, parts
    /// within a plane tens apart, so a part can be moved or added without renumbering the rest. Back to front:
    /// outline, tool behind the head, arms from behind, far leg, backpack, near leg and body, near upper arm, head, near
    /// forearm, hand and tool, far arm with the antennae, backpack from behind. Set by hand in CharacterClipEditing
    /// (2026-12-09): the far arm is drawn over the head, the near upper arm behind it.
    /// </summary>
    public static class RigSortOrder
    {
        public const int OutlineEdge = -10010;
        public const int Outline = -10000;
        /// <summary>The bright line where ground hides the figure: after every part, so their stencil marks are there.</summary>
        public const int CoverRing = 20000;
        /// <summary>Hauled back over the shoulder the tool passes behind the head and the body.</summary>
        public const int ToolBehindHead = 100;
        /// <summary>Seen from behind (ladder) the arms reach away to the frame, behind the head, body and pack.</summary>
        public const int BackArmUpper = 200;
        public const int BackArmFore = 210;
        public const int BackArmHand = 220;
        public const int FarUpperLeg = 1000;
        public const int FarLowerLeg = 1010;
        public const int FarBoot = 1020;
        public const int Backpack = 2000;
        public const int NearUpperLeg = 3000;
        public const int NearLowerLeg = 3010;
        public const int NearBoot = 3020;
        public const int Pelvis = 3030;
        public const int Torso = 3040;
        public const int FarUpperArm = 7000;
        public const int FarForearm = 7010;
        public const int FarHand = 7020;
        public const int Neck = 5000;
        public const int Head = 5010;
        public const int Helmet = 5020;
        public const int NearUpperArm = 4000;
        public const int NearForearm = 6010;
        public const int Tool = 6030;
        public const int NearHand = 6020;
        public const int AntennaFar = 7000;
        public const int AntennaNear = 7010;
        /// <summary>Seen from behind the pack is what shows of the body: in front of everything.</summary>
        public const int BackpackFromBehind = 10000;

        /// <summary>The order for a rig node by its name (CharacterRig.json), or int.MinValue for an unknown one.</summary>
        public static int Of(string node)
        {
            switch (node)
            {
                case "FarUpperLeg":
                    return FarUpperLeg;
                case "FarLowerLeg":
                    return FarLowerLeg;
                case "FarBoot":
                    return FarBoot;
                case "Backpack":
                    return Backpack;
                case "NearUpperLeg":
                    return NearUpperLeg;
                case "NearLowerLeg":
                    return NearLowerLeg;
                case "NearBoot":
                    return NearBoot;
                case "Pelvis":
                    return Pelvis;
                case "Torso":
                    return Torso;
                case "FarUpperArm":
                    return FarUpperArm;
                case "FarForearm":
                    return FarForearm;
                case "FarHand":
                    return FarHand;
                case "Neck":
                    return Neck;
                case "Head":
                    return Head;
                case "Helmet":
                    return Helmet;
                case "NearUpperArm":
                    return NearUpperArm;
                case "NearForearm":
                    return NearForearm;
                case "Pickaxe":
                    return Tool;
                case "NearHand":
                    return NearHand;
                case "AntennaFar":
                    return AntennaFar;
                case "AntennaNear":
                    return AntennaNear;
                default:
                    return int.MinValue;
            }
        }
    }
}
