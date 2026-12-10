using System.Linq;
using BeneathTheVeil.EditorTools.Builder;
using BeneathTheVeil.Environment;
using BeneathTheVeil.Interactions;
using BeneathTheVeil.Presentation;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Timeline;

namespace BeneathTheVeil.EditorTools
{
    /// <summary>Shared, idempotent visual migration. Never changes colliders, routes or Timeline bindings.</summary>
    public static class FinalVisualRefinements
    {
        private static T Load<T>(string path) where T:UnityEngine.Object => AssetDatabase.LoadAssetAtPath<T>(path);
        private static TMP_FontAsset Serif => Load<TMP_FontAsset>("Assets/Game/UI/Fonts/Cinzel SDF.asset");
        private static Material Stone => Load<Material>("Assets/Game/Art/Materials/Props/M_TabletStone.mat");
        private static Mesh Cube => new BuildContext(false).GetOrCreate("Assets/Game/Art/Models/Props/Mesh_EngravedPlaque.asset",()=>
        {var mesh=new MeshBuilder();mesh.Box(Vector3.zero,Vector3.one,1);return mesh.Build("Mesh_EngravedPlaque");});
        private static void Box(Transform parent,string name,Vector3 position,Vector3 size,Material material)
        {
            var child=parent.Find(name);
            var go=child!=null?child.gameObject:Make.Mesh(name,parent,Cube,material,position,default,false);
            go.transform.localPosition=position;go.transform.localRotation=Quaternion.identity;go.transform.localScale=size;
            go.GetComponent<MeshRenderer>().sharedMaterial=material;
            Make.Record(go.transform);Make.Record(go.GetComponent<MeshRenderer>());
        }

        public static void UpgradeCab(GameObject root)
        {
            var cab=root.transform.Find("Cab");if(cab==null) return;
            var source=Load<Material>("Assets/Game/Art/Materials/Props/M_ElevatorGlow.mat");
            var glow=new BuildContext(false).GetOrCreate("Assets/Game/Art/Materials/Props/M_CabSoftGlow.mat",()=>new Material(source){name="M_CabSoftGlow"});
            glow.SetColor("_EmissionColor",new Color(.30f,.20f,.43f));glow.SetFloat("_Smoothness",.2f);EditorUtility.SetDirty(glow);
            var renderer=cab.GetComponent<MeshRenderer>();var materials=renderer.sharedMaterials;
            var stone=materials[0];
            stone.SetTexture("_BaseMap",Stone.GetTexture("_BaseMap"));stone.SetTexture("_BumpMap",Stone.GetTexture("_BumpMap"));
            stone.EnableKeyword("_NORMALMAP");stone.SetFloat("_BumpScale",.45f);stone.SetFloat("_Smoothness",.2f);stone.SetFloat("_Metallic",.05f);
            EditorUtility.SetDirty(stone);materials[1]=glow;renderer.sharedMaterials=materials;Make.Record(renderer);
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;Make.Record(renderer);
            var ceiling=cab.Find("CeilingGlow");if(ceiling!=null){ceiling.GetComponent<Renderer>().sharedMaterial=glow;Make.Record(ceiling.GetComponent<Renderer>());}
            foreach(var light in cab.GetComponentsInChildren<Light>(true))
            {light.intensity=light.name=="CabLight"?2.8f:.75f;light.range=light.name=="CabLight"?5.2f:3.8f;Make.Record(light);}
            var panel=root.transform.Find("ControlPanel");
            if(panel!=null) UpgradeButtons(panel.GetComponent<ElevatorPanel>());
            if(panel!=null) foreach(var light in panel.GetComponentsInChildren<Light>(true))
            {light.intensity=.5f;light.range=2.6f;Make.Record(light);}
            var tympanum=root.transform.Find("Tympanum");
            if(tympanum!=null)
            {
                // The separate backing slab duplicated the cab header (shared top, bottom and back planes) and
                // z-fought with it and the tympanum; the cab mesh header alone now closes the spandrels.
                Remove(root.transform.Find("Door arch backing"));
                var frame=tympanum.GetComponent<Renderer>();frame.sharedMaterial=Stone;frame.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;frame.receiveShadows=false;Make.Record(frame);
                Box(tympanum,"Plaque sill",new Vector3(0,.10f,-.045f),new Vector3(1.75f,.07f,.045f),Load<Material>("Assets/Game/Art/Materials/Props/M_AgedBronze.mat"));
                var number=tympanum.GetComponentInChildren<TMP_Text>();
                number.font=Serif;number.fontSize=3.6f;number.alignment=TextAlignmentOptions.Center;
                number.ForceMeshUpdate(true,true);number.transform.localPosition=new Vector3(0,.27f,-.06f)-number.textBounds.center;
                Make.Record(number);Make.Record(number.transform);
            }
        }

        public static void UpgradeButtons(ElevatorPanel panel)
        {
            var material=new BuildContext(false).GetOrCreate("Assets/Game/Art/Materials/Props/M_ElevatorButtonsUnlit.mat",()=>
                new Material(Shader.Find("Universal Render Pipeline/Unlit")){name="M_ElevatorButtonsUnlit"});
            foreach(var button in panel.Buttons)
            {
                var face=button.transform.Find("Button").GetComponent<MeshRenderer>();face.sharedMaterials=new[]{material,material};Make.Record(face);
                string path="Assets/Game/UI/Fonts/World Elevator Numbers.mat";
                var numberMaterial=new BuildContext(false).GetOrCreate(path,()=>new Material(button.NumberLabel.fontSharedMaterial){name="World Elevator Numbers"});
                var shader=Shader.Find("TextMeshPro/Mobile/Distance Field");if(shader!=null) numberMaterial.shader=shader;
                EditorUtility.SetDirty(numberMaterial);button.NumberLabel.fontSharedMaterial=numberMaterial;Make.Record(button.NumberLabel);
            }
        }

        public static void UpgradeMonument(GameObject root)
        {
            var name=root.transform.Find("Body/Name")?.GetComponent<TMP_Text>();if(name==null) return;
            Box(name.transform.parent,"Engraved name plaque",new Vector3(0,.35f,-.48f),new Vector3(1.02f,.26f,.05f),Stone);
            name.font=Serif;name.enableAutoSizing=true;name.fontSizeMin=1.3f;name.fontSizeMax=1.8f;
            name.rectTransform.sizeDelta=new Vector2(.94f,.22f);name.alignment=TextAlignmentOptions.Center;
            name.color=new Color(.9f,.79f,.59f);name.ForceMeshUpdate(true,true);
            name.transform.localPosition=new Vector3(0,.35f,-.51f)-name.textBounds.center;
            Make.Record(name);Make.Record(name.transform);
        }

        private static Mesh Medallion => new BuildContext(true).GetOrCreate("Assets/Game/Art/Models/Props/Mesh_Floor21Medallion.asset",()=>
        {
            // Stone disc with a bevelled rim (submesh 0) and a raised bronze inner ring (submesh 1); axis +Y, rotated to face the room.
            var mesh=new MeshBuilder();
            mesh.Lathe(new[]{new Vector2(.56f,-.02f),new Vector2(.56f,.06f),new Vector2(.53f,.1f),new Vector2(.47f,.1f)},40,false,Vector3.zero,true,true);
            mesh.UseSubmesh(1);
            mesh.Lathe(new[]{new Vector2(.46f,.1f),new Vector2(.46f,.13f),new Vector2(.42f,.13f),new Vector2(.42f,.1f)},40,false,Vector3.zero,false,false);
            return mesh.Build("Mesh_Floor21Medallion");
        });

        private static void Remove(Transform target)
        {
            if(target==null) return;
            if(PrefabUtility.IsPartOfPrefabInstance(target)) {target.gameObject.SetActive(false);Make.Record(target.gameObject);}
            else Object.DestroyImmediate(target.gameObject);
        }

        /// <summary>Haze tiers from almost clear to opaque near-black, so the architecture fades gradually into a void.</summary>
        private static Material VoidHaze(int tier)
        {
            var original=Load<Material>("Assets/Game/Art/Materials/Effects/M_ShaftHaze.mat");
            string path=tier==3?"Assets/Game/Art/Materials/Effects/M_Floor21CeilingHaze.mat":$"Assets/Game/Art/Materials/Effects/M_Floor21VoidHaze_{tier}.mat";
            var material=new BuildContext(false).GetOrCreate(path,()=>new Material(original){name=System.IO.Path.GetFileNameWithoutExtension(path)});
            material.SetColor("_HazeColor",new Color(.022f,.014f,.045f,1));
            material.SetFloat("_Density",new[]{.22f,.55f,1.15f,2.6f}[tier]);
            material.SetFloat("_EdgeSoftness",.45f);
            EditorUtility.SetDirty(material);
            return material;
        }

        public static void UpgradeChamber(GameObject root)
        {
            var label=root.transform.Find("Architecture/PlaqueText")?.GetComponent<TMP_Text>();
            if(label!=null)
            {
                var old=root.transform.Find("Architecture/Plaque");if(old!=null){old.gameObject.SetActive(false);Make.Record(old.gameObject);}
                var parent=label.transform.parent;
                Remove(parent.Find("Floor 21 engraved lintel"));
                // Circular medallion on the pilaster directly opposite the elevator (0 degrees), so it is
                // centred for a player stepping out of the cabin. Pilaster front face: wall radius minus its scaled depth.
                const float height=3.55f,face=FloorDimensions.WallInner-.324f;
                var medallion=parent.Find("Floor 21 medallion");
                var mesh=Medallion;
                var go=medallion!=null?medallion.gameObject:Make.Mesh("Floor 21 medallion",parent,mesh,Stone,default,default,false);
                go.GetComponent<MeshFilter>().sharedMesh=mesh;
                go.transform.localPosition=new Vector3(0,height,face);go.transform.localRotation=Quaternion.Euler(-90,0,0);go.transform.localScale=Vector3.one;
                // Same stone as the pilaster it is mounted on, with the cabin plaques' aged bronze for the ring.
                var pilaster=root.transform.Find("Architecture/Pilasters/Pilaster_000")?.GetComponent<Renderer>();
                go.GetComponent<MeshRenderer>().sharedMaterials=new[]{pilaster!=null?pilaster.sharedMaterial:Stone,Load<Material>("Assets/Game/Art/Materials/Props/M_AgedBronze.mat")};
                Make.Record(go.GetComponent<MeshFilter>());
                Make.Record(go.transform);Make.Record(go.GetComponent<MeshRenderer>());
                label.text="21";label.font=Serif;label.enableAutoSizing=false;label.fontSize=6f;
                label.rectTransform.sizeDelta=new Vector2(.9f,.72f);label.alignment=TextAlignmentOptions.Center;
                label.textWrappingMode=TextWrappingModes.NoWrap;label.color=new Color(.9f,.79f,.59f);
                label.transform.localRotation=Quaternion.identity;label.transform.localScale=Vector3.one;
                label.ForceMeshUpdate(true,true);
                var bounds=label.textBounds.center;
                label.transform.localPosition=new Vector3(-bounds.x,height-bounds.y,face-.13f);
                Make.Record(label);Make.Record(label.transform);
            }
            var haze=root.transform.Find("Floor21Haze");
            if(haze!=null)
            {
                foreach(Transform layer in haze.Cast<Transform>().ToArray()) if(!layer.name.StartsWith("VoidLayer")) Remove(layer);
                var disc=Load<Mesh>("Assets/Game/Art/Models/Props/Mesh_HazeDisc.asset");
                const int count=11;
                for(int i=0;i<count;i++)
                {
                    float h=4.35f+i*.31f;
                    string name=$"VoidLayer_{i:00}";
                    var existing=haze.Find(name);
                    var layer=existing!=null?existing.gameObject:Make.Mesh(name,haze,disc,VoidHaze(0),default,default,false);
                    layer.transform.localPosition=new Vector3(0,h,0);layer.transform.localEulerAngles=new Vector3(0,h*40,0);layer.transform.localScale=Vector3.one;
                    var renderer=layer.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial=VoidHaze(i<2?0:i<5?1:i<8?2:3);
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
                    Make.Record(layer.transform);Make.Record(renderer);
                }
            }
            foreach(var monument in root.GetComponentsInChildren<Monument>(true)) UpgradeMonument(monument.gameObject);
        }

        /// <summary>Bright haze above the crown that the final ascent visibly rises into (enabled only while awakening).</summary>
        public static void BuildLuminousVeil(AtmosphereBlender blender)
        {
            var material=new BuildContext(false).GetOrCreate("Assets/Game/Art/Materials/Effects/M_LuminousVeil.mat",()=>
                new Material(Load<Material>("Assets/Game/Art/Materials/Effects/M_ShaftHaze.mat")){name="M_LuminousVeil"});
            material.SetColor("_HazeColor",new Color(2.6f,2.42f,2.1f,1));material.SetFloat("_Density",.5f);material.SetFloat("_EdgeSoftness",.5f);
            EditorUtility.SetDirty(material);
            var existing=blender.transform.Find("Luminous Veil");
            var veil=existing!=null?existing.gameObject:new GameObject("Luminous Veil");
            veil.transform.SetParent(blender.transform,false);veil.transform.position=new Vector3(0,9,0);
            var disc=Load<Mesh>("Assets/Game/Art/Models/Props/Mesh_HazeDisc.asset");
            for(int i=0;i<13;i++)
            {
                string name=$"GlowLayer_{i:00}";
                var child=veil.transform.Find(name);
                var layer=child!=null?child.gameObject:Make.Mesh(name,veil.transform,disc,material,default,default,false);
                layer.transform.localPosition=new Vector3(0,i*1.5f,0);layer.transform.localEulerAngles=new Vector3(0,i*47,0);
                layer.transform.localScale=new Vector3(3.6f,1,3.6f);
                var renderer=layer.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            }
            veil.SetActive(false);
            var serialized=new SerializedObject(blender);serialized.FindProperty("luminousVeil").objectReferenceValue=veil;serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Retimes only the existing lift clip: same Timeline asset, length and bindings.</summary>
        public static void RetimeAscent()
        {
            var timeline=Load<TimelineAsset>(AscentTimelineBuilder.TimelinePath);
            var track=timeline.GetOutputTracks().First(t=>t.name=="Platform Lift");
            var clip=track.GetClips().First();clip.duration=AscentTimelineBuilder.LiftClipDuration;
            var animation=((AnimationPlayableAsset)clip.asset).clip;
            AnimationUtility.SetEditorCurve(animation,EditorCurveBinding.FloatCurve(AscentPaths.Lift,typeof(Transform),"m_LocalPosition.y"),AscentTimelineBuilder.LiftCurve());
            EditorUtility.SetDirty(animation);EditorUtility.SetDirty(timeline);
        }

        /// <summary>Book-serif TMP assets for narrative passages (dynamic, referencing the bundled OFL fonts).</summary>
        public static void CreateNarrativeFonts(BeneathTheVeil.UI.GameInterface view)
        {
            TMP_FontAsset Create(string source,string name)
            {
                string path=$"Assets/Game/UI/Fonts/{name} SDF.asset";
                var existing=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if(existing!=null) return existing;
                AssetDatabase.ImportAsset(source);
                var font=AssetDatabase.LoadAssetAtPath<Font>(source);
                if(font==null) throw new System.IO.FileNotFoundException("Requested font missing",source);
                var asset=TMP_FontAsset.CreateFontAsset(font,72,9,UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,1024,1024,AtlasPopulationMode.Dynamic);
                asset.name=name+" SDF";
                AssetDatabase.CreateAsset(asset,path);
                AssetDatabase.AddObjectToAsset(asset.material,asset);
                foreach(Texture2D atlas in asset.atlasTextures) AssetDatabase.AddObjectToAsset(atlas,asset);
                asset.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 !?.,:;'\"-–—…’‘“”()",out _);
                asset.fallbackFontAssetTable=new System.Collections.Generic.List<TMP_FontAsset>{AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/UI/Fonts/Source Sans 3 SDF.asset")};
                EditorUtility.SetDirty(asset);
                return asset;
            }
            var regular=Create("Assets/Game/UI/Fonts/LibreBaskerville-Regular.ttf","Libre Baskerville");
            var italic=Create("Assets/Game/UI/Fonts/LibreBaskerville-Italic.ttf","Libre Baskerville Italic");
            if(view!=null){Wire.Ref(view,"narrativeFont",regular);Wire.Ref(view,"narrativeItalicFont",italic);}
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Faster ascent (about 3×) on the same Timeline asset, so its GUID and scene bindings are kept: the
        /// monument convergence keeps its timing; lift, look, atmosphere, white-out, camera activation and the
        /// swell audio are re-timed from the builder constants and their clip curves refilled in place.
        /// </summary>
        public static void RetimeFastAscent()
        {
            var timeline=Load<TimelineAsset>(AscentTimelineBuilder.TimelinePath);
            TimelineClip Only(string track)=>timeline.GetOutputTracks().First(t=>t.name==track).GetClips().First();
            void Refill(TimelineClip clip,System.Action<AnimationClip> fill)
            {
                var animation=((AnimationPlayableAsset)clip.asset).clip;
                animation.ClearCurves();fill(animation);EditorUtility.SetDirty(animation);
            }
            var lift=Only("Platform Lift");lift.start=AscentTimelineBuilder.LiftStart;lift.duration=AscentTimelineBuilder.LiftClipDuration;
            Refill(lift,AscentTimelineBuilder.FillPlatformLift);
            var look=Only("Camera Look");look.start=0;look.duration=AscentTimelineBuilder.WhiteEnd;Refill(look,AscentTimelineBuilder.FillCameraLook);
            var atmosphere=Only("Atmosphere");atmosphere.start=AscentTimelineBuilder.LiftStart;atmosphere.duration=AscentTimelineBuilder.LiftDuration;
            Refill(atmosphere,AscentTimelineBuilder.FillAtmosphere);
            var white=Only("White Out");white.start=AscentTimelineBuilder.WhiteStart;white.duration=AscentTimelineBuilder.WhiteEnd-AscentTimelineBuilder.WhiteStart;
            Refill(white,AscentTimelineBuilder.FillWhiteOut);
            var camera=Only("Cinematic Camera");camera.duration=AscentTimelineBuilder.Duration-camera.start;
            foreach(var clip in timeline.GetOutputTracks().OfType<AudioTrack>().SelectMany(t=>t.GetClips()))
                if(clip.start>=AscentTimelineBuilder.LiftStart-.01f)
                {clip.duration=Mathf.Min((float)clip.duration,AscentTimelineBuilder.Duration-(float)clip.start);clip.easeOutDuration=3;}
            timeline.fixedDuration=AscentTimelineBuilder.Duration;
            EditorUtility.SetDirty(timeline);AssetDatabase.SaveAssets();
            Debug.Log($"[Ascent timeline] Ascent re-timed: {AscentTimelineBuilder.Duration}s, crown at +{AscentTimelineBuilder.LiftDuration}s, top speed {AscentTimelineBuilder.LiftTopSpeed:F1} m/s.");
        }

        /// <summary>
        /// On the existing Timeline asset (GUID and bindings kept): the Tower's Heart buildup and burst
        /// happen before the lift, so lift, atmosphere, white-out, camera and the ascent swell move later together
        /// (the lift's curve and speed are unchanged); the camera keeps one forward view during the ascent; the stream
        /// and convergence particle objects stay active to the end so their particles fade out naturally.
        /// </summary>
        public static void ApplyTowersHeartAscent()
        {
            var timeline=Load<TimelineAsset>(AscentTimelineBuilder.TimelinePath);
            TimelineClip Only(string track)=>timeline.GetOutputTracks().First(t=>t.name==track||t.name.StartsWith(track)).GetClips().First();
            void Refill(TimelineClip clip,System.Action<AnimationClip> fill)
            {
                var animation=((AnimationPlayableAsset)clip.asset).clip;
                animation.ClearCurves();fill(animation);EditorUtility.SetDirty(animation);
            }
            var lift=Only("Platform Lift");lift.start=AscentTimelineBuilder.LiftStart;lift.duration=AscentTimelineBuilder.LiftClipDuration;
            Refill(lift,AscentTimelineBuilder.FillPlatformLift);
            var look=Only("Camera Look");look.start=0;look.duration=AscentTimelineBuilder.WhiteEnd;Refill(look,AscentTimelineBuilder.FillCameraLook);
            var atmosphere=Only("Atmosphere");atmosphere.start=AscentTimelineBuilder.LiftStart;atmosphere.duration=AscentTimelineBuilder.LiftDuration;
            Refill(atmosphere,AscentTimelineBuilder.FillAtmosphere);
            var white=Only("White Out");white.start=AscentTimelineBuilder.WhiteStart;white.duration=AscentTimelineBuilder.WhiteEnd-AscentTimelineBuilder.WhiteStart;
            Refill(white,AscentTimelineBuilder.FillWhiteOut);
            var camera=Only("Cinematic Camera");camera.duration=AscentTimelineBuilder.Duration-camera.start;
            var streams=Only("Energy Streams");streams.duration=AscentTimelineBuilder.Duration-streams.start;
            var burst=Only("Convergence Burst");burst.start=AscentTiming.Burst;burst.duration=AscentTimelineBuilder.Duration-burst.start;
            var haze=Only("Floor 21 Haze");haze.duration=AscentTimelineBuilder.LiftStart-.5f-haze.start;
            foreach(var clip in timeline.GetOutputTracks().OfType<AudioTrack>().SelectMany(t=>t.GetClips()))
            {
                var audio=(clip.asset as AudioPlayableAsset)?.clip;
                if(audio==null || !audio.name.Contains("ascent_swell")) continue;
                clip.start=AscentTimelineBuilder.LiftStart;clip.duration=Mathf.Min(audio.length,AscentTimelineBuilder.Duration-AscentTimelineBuilder.LiftStart);clip.easeOutDuration=3;
            }
            timeline.fixedDuration=AscentTimelineBuilder.Duration;
            EditorUtility.SetDirty(timeline);AssetDatabase.SaveAssets();
            Debug.Log($"[Tower's Heart] Ascent re-timed: {AscentTimelineBuilder.Duration}s, burst at {BeneathTheVeil.Presentation.AscentTiming.Burst}s, lift at {AscentTimelineBuilder.LiftStart}s.");
        }

        /// <summary>Authors the Floor 21 medallion, void haze, luminous veil and ascent easing.</summary>
        public static void ApplyChamberAtmosphere()
        {
            Edit("Assets/Game/Prefabs/Floors/Floor_21_FinalChamber.prefab",UpgradeChamber);
            RetimeAscent();
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            UpgradeChamber(Object.FindFirstObjectByType<FinalChamber>().gameObject);
            BuildLuminousVeil(Object.FindFirstObjectByType<AtmosphereBlender>());
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("[Chamber atmosphere] Floor 21 medallion/void haze, luminous veil and lift easing applied. Timeline length and bindings unchanged.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// Chest readability: chest-only copies of the wood and bronze (shared materials stay untouched),
        /// with lighter plum wood, brighter bands and lock with a faint warm self-light, plus one small
        /// unshadowed key light in front. Readable at a glance, still dimmer than gems and sanctuaries.
        /// </summary>
        public static void UpgradeChest(GameObject root)
        {
            var body=root.transform.Find("Body")?.GetComponent<MeshRenderer>();var lid=root.transform.Find("Lid")?.GetComponent<MeshRenderer>();
            if(body==null || lid==null) return;
            var ctx=new BuildContext(false);
            var wood=ctx.GetOrCreate("Assets/Game/Art/Materials/Props/M_ChestWood.mat",()=>new Material(Load<Material>("Assets/Game/Art/Materials/Props/M_DarkWood.mat")){name="M_ChestWood"});
            wood.SetColor("_BaseColor",new Color32(0x86,0x62,0x70,255));wood.SetFloat("_Smoothness",.32f);EditorUtility.SetDirty(wood);
            var bands=ctx.GetOrCreate("Assets/Game/Art/Materials/Props/M_ChestBands.mat",()=>new Material(Load<Material>("Assets/Game/Art/Materials/Props/M_AgedBronze.mat")){name="M_ChestBands"});
            bands.SetColor("_BaseColor",new Color32(0xBE,0x93,0x62,255));bands.SetFloat("_Metallic",.6f);bands.SetFloat("_Smoothness",.55f);
            bands.EnableKeyword("_EMISSION");bands.SetColor("_EmissionColor",new Color(.07f,.045f,.022f));
            bands.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;EditorUtility.SetDirty(bands);
            foreach(var renderer in new[]{body,lid})
            {
                var materials=renderer.sharedMaterials;
                materials[0]=wood;if(materials.Length>1) materials[1]=bands;
                renderer.sharedMaterials=materials;Make.Record(renderer);
            }
            var key=root.transform.Find("Chest key light");
            Light light=key!=null?key.GetComponent<Light>():Fx.PointLight(root.transform,"Chest key light",Vector3.zero,Color.white,1,1);
            light.transform.localPosition=new Vector3(0,.95f,-.75f);
            light.color=new Color(.95f,.86f,1f);light.intensity=.7f;light.range=1.9f;light.shadows=LightShadows.None;
            Make.Record(light);Make.Record(light.transform);
        }

        /// <summary>
        /// Physical inscription tablet: classical serif engraving and a raised bronze status plaque on the
        /// slab's lower edge carrying the identity label (its Sun/Moon/Unknown mark is added at runtime).
        /// </summary>
        public static void UpgradeTablet(GameObject root)
        {
            var slab=root.transform.Find("Slab");if(slab==null) return;
            Box(slab,"Status plaque",new Vector3(0,.052f,-.262f),new Vector3(.66f,.024f,.1f),Load<Material>("Assets/Game/Art/Materials/Props/M_DarkIron.mat"));
            var plaque=slab.Find("Status plaque").GetComponent<MeshRenderer>();plaque.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;Make.Record(plaque);
            foreach(var text in new[]{slab.Find("Inscription")?.GetComponent<TMP_Text>(),slab.Find("StateLabel")?.GetComponent<TMP_Text>()})
            {
                if(text==null || Serif==null) continue;
                text.font=Serif;text.fontSharedMaterial=Serif.material;Make.Record(text);
            }
            var label=slab.Find("StateLabel")?.GetComponent<TMP_Text>();
            if(label!=null)
            {
                label.enableAutoSizing=false;label.fontSize=.36f;label.alignment=TextAlignmentOptions.Center;
                label.textWrappingMode=TextWrappingModes.NoWrap;label.margin=Vector4.zero;label.characterSpacing=6;
                label.rectTransform.sizeDelta=new Vector2(.56f,.075f);
                label.transform.localPosition=new Vector3(0,.0655f,-.262f);label.transform.localEulerAngles=new Vector3(90,0,0);
                Make.Record(label);Make.Record(label.transform);
            }
        }

        /// <summary>Updates elevator header geometry to avoid coplanar faces and aligns the panel header.</summary>
        public static void ApplyElevatorHeaderLayout()
        {
            var architecture=new ArchitectureMeshes(new BuildContext(true));
            _=architecture.ElevatorCab;_=architecture.OpeningFrames;_=architecture.BlindWindow;
            // Wall arches sampled on the true semicircle (GUIDs kept, so floor prefabs and MeshColliders follow).
            _=architecture.Wall;_=architecture.FoundationWall(FinalChamberBuilder.ChamberHeight);
            _=new PropMeshes(new BuildContext(true)).ElevatorPanelPlate;
            RetimeFastAscent();
            Edit("Assets/Game/Prefabs/Architecture/ElevatorUnit.prefab",root=>{UpgradeCab(root);ProductionInstaller.UpgradePanel(root.GetComponentInChildren<ElevatorPanel>(true));});
            Edit("Assets/Game/Prefabs/Interactables/TreasureChest.prefab",UpgradeChest);
            _=new PropMeshes(new BuildContext(true)).TabletSlab;
            Edit("Assets/Game/Prefabs/Interactables/InscriptionTablet.prefab",UpgradeTablet);
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            foreach(var chest in Object.FindObjectsByType<TreasureChest>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(chest.transform.Find("Chest key light")!=null) UpgradeChest(chest.gameObject);
            foreach(var tablet in Object.FindObjectsByType<InscriptionTablet>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(tablet.transform.Find("Slab/Status plaque")!=null) UpgradeTablet(tablet.gameObject);
            int count=0;
            foreach(var panel in Object.FindObjectsByType<ElevatorPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {UpgradeCab(panel.transform.parent.gameObject);ProductionInstaller.UpgradePanel(panel);count++;}
            CreateNarrativeFonts(Object.FindFirstObjectByType<BeneathTheVeil.UI.GameInterface>());
            // Elevator drain: reuse the "wisdom absorb" swell (slowed at runtime) as the pressure tone.
            Wire.Ref(Object.FindFirstObjectByType<BeneathTheVeil.UI.GameInterface>(),"travelDrainSound",Clips.Sfx("sfx_wisdom_absorb"));
            // Awakening title swell: the existing sanctuary-restoration chord.
            Wire.Ref(Object.FindFirstObjectByType<BeneathTheVeil.UI.GameInterface>(),"awakeningSwell",Clips.Sfx("sfx_sanctuary_restore"));
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log($"[Elevator header] Elevator header and panel header updated on prefab and {count} scene instances. Colliders unchanged.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// "Cinzel Black SDF", a dynamic TMP asset of Cinzel-Black.ttf (the variable Cinzel's own named
        /// weight-900 instance, same OFL licence), wired as the display-title font of the scene's GameInterface.
        /// </summary>
        public static void CreateTitleFont()
        {
            const string source="Assets/Game/UI/Fonts/Cinzel-Black.ttf",path="Assets/Game/UI/Fonts/Cinzel Black SDF.asset";
            var asset=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if(asset!=null && asset.atlasPadding<26){AssetDatabase.DeleteAsset(path);asset=null;}
            if(asset==null)
            {
                AssetDatabase.ImportAsset(source);
                var font=AssetDatabase.LoadAssetAtPath<Font>(source);
                if(font==null) throw new System.IO.FileNotFoundException("Requested font missing",source);
                // A wide SDF padding (about a quarter em) leaves room for the menu title's large soft shadow.
                asset=TMP_FontAsset.CreateFontAsset(font,96,26,UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,2048,2048,AtlasPopulationMode.Dynamic);
                asset.name="Cinzel Black SDF";
                AssetDatabase.CreateAsset(asset,path);
                AssetDatabase.AddObjectToAsset(asset.material,asset);
                foreach(Texture2D atlas in asset.atlasTextures) AssetDatabase.AddObjectToAsset(atlas,asset);
                asset.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZ abcdefghijklmnopqrstuvwxyz0123456789",out _);
                asset.fallbackFontAssetTable=new System.Collections.Generic.List<TMP_FontAsset>{Serif};
                EditorUtility.SetDirty(asset);
            }
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            var view=Object.FindFirstObjectByType<BeneathTheVeil.UI.GameInterface>();
            Wire.Ref(view,"displayTitleFont",asset);
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("[Title font] Cinzel Black SDF wired to "+view.name);
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// the tile walk/run clips of "Footsteps - Essentials" (Nox_Sound, Unity Asset Store) gathered
        /// into Resources/Audio/TileFootsteps for the game's own footstep component.
        /// </summary>
        public static void ApplyFootsteps()
        {
            const string pack="Assets/Footsteps - Essentials/Footsteps_Tile/";
            AudioClip[] Clips(string folder)=>AssetDatabase.FindAssets("t:AudioClip",new[]{pack+folder})
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p=>p).Select(AssetDatabase.LoadAssetAtPath<AudioClip>).Where(c=>c!=null).ToArray();
            var walk=Clips("Footsteps_Tile_Walk");var run=Clips("Footsteps_Tile_Run");
            if(walk.Length==0||run.Length==0) throw new System.IO.FileNotFoundException("Footstep clips missing under "+pack);
            const string folder="Assets/Game/Resources/Audio",path=folder+"/TileFootsteps.asset";
            if(!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Game/Resources","Audio");
            var set=AssetDatabase.LoadAssetAtPath<BeneathTheVeil.Player.FootstepSet>(path);
            if(set==null){set=ScriptableObject.CreateInstance<BeneathTheVeil.Player.FootstepSet>();AssetDatabase.CreateAsset(set,path);}
            set.walk=walk;set.run=run;
            EditorUtility.SetDirty(set);AssetDatabase.SaveAssets();
            Debug.Log($"[Footsteps] {walk.Length} walk and {run.Length} run tile clips assigned.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>regenerates the shared chest lid (GUID kept) without the coplanar band undersides.</summary>
        public static void ApplyChestLidFix()
        {
            _=new PropMeshes(new BuildContext(true)).ChestLid;
            AssetDatabase.SaveAssets();
            Debug.Log("[Chest lid] Mesh_ChestLid regenerated; band undersides inset "+PropMeshes.LidBandInset+" m.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void Apply()
        {
            _=new ArchitectureMeshes(new BuildContext(true)).ElevatorCab;
            Edit("Assets/Game/Prefabs/Architecture/ElevatorUnit.prefab",UpgradeCab);
            foreach(string guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Game/Prefabs/Architecture/Monuments"}))
                Edit(AssetDatabase.GUIDToAssetPath(guid),UpgradeMonument);
            Edit("Assets/Game/Prefabs/Floors/Floor_21_FinalChamber.prefab",UpgradeChamber);
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            foreach(var panel in Object.FindObjectsByType<ElevatorPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None)) UpgradeCab(panel.transform.parent.gameObject);
            UpgradeChamber(Object.FindFirstObjectByType<FinalChamber>().gameObject);
            Wire.Ref(Object.FindFirstObjectByType<BeneathTheVeil.UI.GameInterface>(),"endingAmbience",Clips.Ambience("amb_sanctuary_peace"));
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("[Final visual pass] Shared prefabs and generated cabin/chamber instances updated. Colliders and Timeline unchanged.");
            EditorApplication.Exit(0);
        }

        /// <summary>
        /// Sanctuary-less floors: splits the Wisdom archway trim out of the elevator frames and adds the curved brick
        /// infill (inactive until the floor is revealed empty) to every ordinary floor prefab and scene floor.
        /// </summary>
        public static void ApplySanctuaryWalls()
        {
            var architecture=new ArchitectureMeshes(new BuildContext(true));
            _=architecture.OpeningFrames;_=architecture.WisdomOpeningFrame;_=architecture.WisdomInfill;
            AssetDatabase.SaveAssets();
            // Base first, then theme variants, then the gem floors built on them.
            var paths=AssetDatabase.FindAssets("t:Prefab",new[]{BuildPaths.PrefabsFloors}).Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p=>p.EndsWith("Floor_Base.prefab")?0:p.Contains("/GemFloors/")?2:1).ToList();
            int prefabs=0;
            foreach(string path in paths)
            {
                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(asset==null||asset.GetComponent<TowerFloor>()==null) continue;
                Edit(path,root=>AddSanctuaryWall(root,architecture));prefabs++;
            }
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            int floors=0;
            foreach(var floor in Object.FindObjectsByType<TowerFloor>(FindObjectsInactive.Include,FindObjectsSortMode.None)){AddSanctuaryWall(floor.gameObject,architecture);floors++;}
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log($"[Sanctuary walls] Infill added to {prefabs} floor prefabs and {floors} scene floors.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Discovery feedback: the existing recovery chime, played softer and higher for "Wisdom deepens".</summary>
        public static void ApplyDiscoveryAudio()
        {
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            Wire.Ref(Object.FindFirstObjectByType<BeneathTheVeil.UI.GameInterface>(),"discoveryChime",Clips.Sfx("sfx_recovery_chime"));
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("[Discovery audio] Chime assigned.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// Empty-sanctuary floors: adds "OuterWallSealed" (the ordinary wall ring without the sanctuary entrance,
        /// a duplicate of OuterWall with the same materials, collider and flags) to every floor prefab and scene floor.
        /// </summary>
        public static void ApplySealedWalls()
        {
            var architecture=new ArchitectureMeshes(new BuildContext(true));
            var sealedMesh=architecture.SealedWall;AssetDatabase.SaveAssets();
            var paths=AssetDatabase.FindAssets("t:Prefab",new[]{BuildPaths.PrefabsFloors}).Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p=>p.EndsWith("Floor_Base.prefab")?0:p.Contains("/GemFloors/")?2:1).ToList();
            int prefabs=0;
            foreach(string path in paths)
            {
                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if(asset==null||asset.GetComponent<TowerFloor>()==null) continue;
                Edit(path,root=>AddSealedWall(root,sealedMesh));prefabs++;
            }
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene);
            int floors=0;
            foreach(var floor in Object.FindObjectsByType<TowerFloor>(FindObjectsInactive.Include,FindObjectsSortMode.None)) if(AddSealedWall(floor.gameObject,sealedMesh)) floors++;
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log($"[Sealed walls] Prefabs processed {prefabs}; scene floors given a new sealed wall {floors}.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static bool AddSealedWall(GameObject root,Mesh sealedMesh)
        {
            Transform architecture=root.transform.Find("Architecture");
            var wall=architecture!=null?architecture.Find("OuterWall"):null;
            if(wall==null||architecture.Find("WisdomAlcove")==null) return false;
            Transform sealedWall=architecture.Find("OuterWallSealed");
            bool created=sealedWall==null;
            if(created)
            {
                sealedWall=Object.Instantiate(wall.gameObject,architecture).transform;
                sealedWall.name="OuterWallSealed";
                sealedWall.SetSiblingIndex(wall.GetSiblingIndex()+1);
            }
            sealedWall.localPosition=wall.localPosition;sealedWall.localRotation=wall.localRotation;sealedWall.localScale=wall.localScale;
            sealedWall.GetComponent<MeshFilter>().sharedMesh=sealedMesh;
            sealedWall.GetComponent<MeshRenderer>().sharedMaterials=wall.GetComponent<MeshRenderer>().sharedMaterials;
            var collider=sealedWall.GetComponent<MeshCollider>();if(collider!=null) collider.sharedMesh=sealedMesh;
            GameObjectUtility.SetStaticEditorFlags(sealedWall.gameObject,GameObjectUtility.GetStaticEditorFlags(wall.gameObject));
            sealedWall.gameObject.layer=wall.gameObject.layer;
            sealedWall.gameObject.SetActive(false);
            return created;
        }

        /// <summary>Sconces: regenerates the brazier mesh in place (same asset GUID) so every floor's bracket meets its pilaster.</summary>
        public static void ApplySconceBrackets()
        {
            var mesh=new PropMeshes(new BuildContext(true)).Brazier;
            EditorUtility.SetDirty(mesh);AssetDatabase.SaveAssets();
            Debug.Log($"[Sconce brackets] Brazier mesh rebuilt: bounds {mesh.bounds}.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// Item 41: the restored halo arc and the two floating cap crystals move forward (SanctuaryPoses.TopForward)
        /// so the arc is centred over the pillar caps, and every sanctuary moves back (FloorPrefabBuilder.SanctuaryPosition)
        /// so the arc stands at the alcove's entrance arch. Clips are rebuilt in place; nothing else changes.
        /// </summary>
        public static void ApplySanctuaryPlacement()
        {
            var ctx=new BuildContext(true);
            var props=new PropMeshes(ctx);
            new AnimationAssetBuilder(ctx,new ArchitectureMeshes(new BuildContext(false)),props).SanctuaryClips();
            AssetDatabase.SaveAssets();
            Edit("Assets/Game/Prefabs/Interactables/Sanctuary.prefab",root=>
            {
                for(int side=0;side<2;side++)
                {
                    Transform crystal=root.transform.Find("RestoredGlow/"+(side==0?"CapCrystal_L":"CapCrystal_R"));
                    if(crystal!=null) crystal.localPosition=SanctuaryPoses.CapCrystal(side);
                }
            });
            int prefabs=0,floors=0;
            foreach(string guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Game/Prefabs/Floors"}))
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);
                var root=PrefabUtility.LoadPrefabContents(path);
                var floor=root.GetComponent<TowerFloor>();
                bool changed=floor!=null&&floor.Sanctuary!=null&&floor.Sanctuary.transform.localPosition!=FloorPrefabBuilder.SanctuaryPosition;
                if(changed){floor.Sanctuary.transform.localPosition=FloorPrefabBuilder.SanctuaryPosition;PrefabUtility.SaveAsPrefabAsset(root,path);prefabs++;}
                PrefabUtility.UnloadPrefabContents(root);
            }
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene,OpenSceneMode.Single);
            foreach(var floor in Object.FindObjectsByType<TowerFloor>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if(floor.Sanctuary==null) continue;
                floor.Sanctuary.transform.localPosition=FloorPrefabBuilder.SanctuaryPosition;
                Make.Record(floor.Sanctuary.transform);floors++;
            }
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Sanctuary placement] Clips rebuilt; {prefabs} floor prefabs and {floors} scene sanctuaries moved to {FloorPrefabBuilder.SanctuaryPosition}.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// Item 42: the elevator panel's floor sign in Cinzel (the tower's serif) with a dedicated SDF material:
        /// face dilation for a semibold weight and a thin dark outline so the warm glyphs hold against the purple light.
        /// "FLOOR" keeps spaced capitals; the number is set much larger (ElevatorPanel.SignText). Plate, lights and
        /// placement are untouched.
        /// </summary>
        public static void StyleFloorSign(TMP_Text label)
        {
            const string path="Assets/Game/UI/Fonts/World Floor Sign.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material==null)
            {
                material=new Material(Serif.material){name="World Floor Sign"};
                AssetDatabase.CreateAsset(material,path);
            }
            material.SetFloat("_FaceDilate",.22f);
            material.SetFloat("_OutlineWidth",.09f);
            material.SetColor("_OutlineColor",new Color(.09f,.03f,.12f,1f));
            material.EnableKeyword("OUTLINE_ON");
            EditorUtility.SetDirty(material);
            label.font=Serif;label.fontSharedMaterial=material;label.fontStyle=FontStyles.Normal;
            label.extraPadding=true;
            label.alignment=TextAlignmentOptions.Midline;label.textWrappingMode=TextWrappingModes.NoWrap;
            label.enableAutoSizing=true;label.fontSizeMin=.3f;label.fontSizeMax=.95f;
            label.characterSpacing=0;label.lineSpacing=-22;label.margin=Vector4.zero;
            label.rectTransform.anchorMin=label.rectTransform.anchorMax=label.rectTransform.pivot=new Vector2(.5f,.5f);
            label.rectTransform.sizeDelta=new Vector2(.80f,.28f);
            // Keep each panel's own floor number (the session rewrites it at runtime anyway).
            var floor=label.GetComponentInParent<TowerFloor>(true);
            int number=floor!=null&&floor.FloorNumber>=1&&floor.FloorNumber<=21?floor.FloorNumber:1;
            label.text=ElevatorPanel.SignText("FLOOR",number);
            // the FLOOR + number group is centred (by its visible glyphs) between the purple divider
            // and the plate's new top edge, and horizontally.
            label.transform.localPosition=new Vector3(0,ElevatorInterior.SignCentreY,-.055f);
            label.ForceMeshUpdate(true,true);
            // Exclude SDF padding: the larger number has more transparent padding than FLOOR,
            // so centring the mesh alone leaves the actual lettering visibly too high.
            var inkBounds=new Bounds();bool hasInk=false;
            for(int i=0;i<label.textInfo.characterCount;i++)
            {
                var glyph=label.textInfo.characterInfo[i];
                if(!glyph.isVisible || char.IsControl(glyph.character)) continue;
                var metrics=glyph.textElement.glyph.metrics;
                float left=glyph.origin+metrics.horizontalBearingX*glyph.scale;
                float top=glyph.baseLine+metrics.horizontalBearingY*glyph.scale;
                var min=new Vector3(left,top-metrics.height*glyph.scale,0);
                var max=new Vector3(left+metrics.width*glyph.scale,top,0);
                if(!hasInk){inkBounds=new Bounds(min,Vector3.zero);hasInk=true;}
                inkBounds.Encapsulate(min);inkBounds.Encapsulate(max);
            }
            if(hasInk) label.transform.localPosition=new Vector3(-inkBounds.center.x,ElevatorInterior.SignCentreY-inkBounds.center.y,-.055f);
            Make.Record(label);Make.Record(label.transform);
        }

        public static void ApplyFloorSignTypography()
        {
            int prefabs=0,panels=0;
            foreach(string guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Game/Prefabs"}))
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);
                var root=PrefabUtility.LoadPrefabContents(path);
                var labels=root.GetComponentsInChildren<ElevatorPanel>(true).Select(p=>p.transform.Find("TravelIndicator")).Where(t=>t!=null).ToList();
                foreach(var t in labels) StyleFloorSign(t.GetComponent<TMP_Text>());
                if(labels.Count>0){PrefabUtility.SaveAsPrefabAsset(root,path);prefabs++;}
                PrefabUtility.UnloadPrefabContents(root);
            }
            var scene=EditorSceneManager.OpenScene(BuildPaths.MainScene,OpenSceneMode.Single);
            foreach(var panel in Object.FindObjectsByType<ElevatorPanel>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                var t=panel.transform.Find("TravelIndicator");if(t==null) continue;
                StyleFloorSign(t.GetComponent<TMP_Text>());panels++;
            }
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Floor signs] Styled in {prefabs} prefabs and {panels} scene panels.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// Item 43: adds the post-elevator ripple pass (NauseaRippleFeature) with its material to the URP renderers.
        /// The pass runs only while the arrival effect sets a strength above zero.
        /// </summary>
        public static void ApplyNauseaRipple()
        {
            const string materialPath="Assets/Game/Art/Materials/FX/M_NauseaRipple.mat";
            BuildContext.EnsureFolder("Assets/Game/Art/Materials/FX");
            var shader=Shader.Find("Hidden/BeneathTheVeil/NauseaRipple");
            if(shader==null) throw new System.Exception("Nausea ripple shader missing");
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null){material=new Material(shader){name="M_NauseaRipple"};AssetDatabase.CreateAsset(material,materialPath);}
            material.shader=shader;EditorUtility.SetDirty(material);
            int added=0;
            foreach(string path in new[]{"Assets/Settings/PC_Renderer.asset","Assets/Settings/Mobile_Renderer.asset"})
            {
                var data=AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.ScriptableRendererData>(path);
                if(data==null) continue;
                var feature=data.rendererFeatures.OfType<NauseaRippleFeature>().FirstOrDefault();
                if(feature==null)
                {
                    feature=ScriptableObject.CreateInstance<NauseaRippleFeature>();feature.name="NauseaRipple";
                    AssetDatabase.AddObjectToAsset(feature,data);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature,out string _,out long localId);
                    var so=new SerializedObject(data);
                    var features=so.FindProperty("m_RendererFeatures");var map=so.FindProperty("m_RendererFeatureMap");
                    features.arraySize++;features.GetArrayElementAtIndex(features.arraySize-1).objectReferenceValue=feature;
                    map.arraySize++;map.GetArrayElementAtIndex(map.arraySize-1).longValue=localId;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    added++;
                }
                feature.Material=material;feature.SetActive(true);
                EditorUtility.SetDirty(feature);EditorUtility.SetDirty(data);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Nausea ripple] Feature added to {added} renderer(s); material {materialPath}.");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>
        /// adds the guided tutorial's silhouette glow pass (GuideSilhouetteFeature) to the URP renderers.
        /// Its shader lives in Resources, so it ships with the player; the pass runs only while an objective glows.
        /// </summary>
        public static void ApplyGuideSilhouette()
        {
            int added=0;
            foreach(string path in new[]{"Assets/Settings/PC_Renderer.asset","Assets/Settings/Mobile_Renderer.asset"})
            {
                var data=AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.ScriptableRendererData>(path);
                if(data==null) continue;
                var feature=data.rendererFeatures.OfType<GuideSilhouetteFeature>().FirstOrDefault();
                if(feature==null)
                {
                    feature=ScriptableObject.CreateInstance<GuideSilhouetteFeature>();feature.name="GuideSilhouette";
                    AssetDatabase.AddObjectToAsset(feature,data);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature,out string _,out long localId);
                    var so=new SerializedObject(data);
                    var features=so.FindProperty("m_RendererFeatures");var map=so.FindProperty("m_RendererFeatureMap");
                    features.arraySize++;features.GetArrayElementAtIndex(features.arraySize-1).objectReferenceValue=feature;
                    map.arraySize++;map.GetArrayElementAtIndex(map.arraySize-1).longValue=localId;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    added++;
                }
                feature.SetActive(true);
                EditorUtility.SetDirty(feature);EditorUtility.SetDirty(data);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Guide silhouette] Feature added to {added} renderer(s).");
            if(Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void AddSanctuaryWall(GameObject root,ArchitectureMeshes meshes)
        {
            Transform architecture=root.transform.Find("Architecture");
            var wall=architecture!=null?architecture.Find("OuterWall"):null;
            var frames=architecture!=null?architecture.Find("OpeningFrames"):null;
            if(wall==null||frames==null||architecture.Find("WisdomAlcove")==null) return;
            Material[] wallMaterials=wall.GetComponent<MeshRenderer>().sharedMaterials;
            Material trim=frames.GetComponent<MeshRenderer>().sharedMaterial;
            Transform frame=architecture.Find("WisdomOpeningFrame");
            if(frame==null) frame=Make.Mesh("WisdomOpeningFrame",architecture,meshes.WisdomOpeningFrame,trim,default,default,true,true).transform;
            frame.GetComponent<MeshRenderer>().sharedMaterials=new[]{trim};
            Transform infill=architecture.Find("WisdomInfill");
            if(infill==null)
            {
                infill=Make.Mesh("WisdomInfill",architecture,meshes.WisdomInfill,wallMaterials,default,default,true,true).transform;
                infill.gameObject.AddComponent<MeshCollider>().sharedMesh=meshes.WisdomInfill;
                infill.gameObject.SetActive(false);
            }
            infill.GetComponent<MeshRenderer>().sharedMaterials=wallMaterials;
            infill.SetSiblingIndex(architecture.Find("WisdomAlcove").GetSiblingIndex()+1);
        }

        private static void Edit(string path,System.Action<GameObject> action)
        {
            var root=PrefabUtility.LoadPrefabContents(path);action(root);PrefabUtility.SaveAsPrefabAsset(root,path);PrefabUtility.UnloadPrefabContents(root);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
