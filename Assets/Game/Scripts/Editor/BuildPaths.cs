namespace BeneathTheVeil.EditorTools
{
    /// <summary>Project folder and asset paths used by the editor build tools, in one place.</summary>
    public static class BuildPaths
    {
        public const string Root = "Assets/Game";
        public const string Scenes = Root + "/Scenes";
        public const string MainScene = Scenes + "/BeneathTheVeil_Tower.unity";

        public const string Models = Root + "/Art/Models";
        public const string Materials = Root + "/Art/Materials";
        public const string Textures = Root + "/Art/Textures";
        public const string Shaders = Root + "/Art/Shaders";

        public const string PrefabsArchitecture = Root + "/Prefabs/Architecture";
        public const string PrefabsFloors = Root + "/Prefabs/Floors";
        public const string PrefabsInteractables = Root + "/Prefabs/Interactables";
        public const string PrefabsEffects = Root + "/Prefabs/Effects";
        public const string PrefabsDecor = Root + "/Prefabs/Decor";
        public const string PrefabsCore = Root + "/Prefabs/Core";

        public const string Animation = Root + "/Animation";
        public const string Cinematics = Root + "/Cinematics";
        public const string Audio = Root + "/Audio";
        public const string Data = Root + "/Data";
        public const string Input = Root + "/Input";
        public const string Settings = Root + "/Settings";

        public const string VeilShader = Shaders + "/SG_WisdomVeil.shadergraph";
        public const string MagicShader = Shaders + "/SG_MagicEmissive.shadergraph";
        public const string HazeShader = Shaders + "/SG_DreamHaze.shadergraph";
    }
}
