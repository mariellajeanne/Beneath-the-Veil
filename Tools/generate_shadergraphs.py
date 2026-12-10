"""
Generates the project's Shader Graph assets (.shadergraph) for Beneath the Veil.

Run from the project root:  python Tools/generate_shadergraphs.py
Output: Assets/Game/Art/Shaders/SG_*.shadergraph

Why a generator? The graphs were authored by script so they could be created
without an open Editor. The result is an ordinary Shader Graph: open it in Unity,
move nodes, tweak values and save; from then on the .shadergraph file is the
source of truth. Re-running this script overwrites the three files, so only do
that if you have not edited them by hand.

The node and slot JSON is copied from Shader Graph's own sample files in
Library/PackageCache, so the serialisation matches the installed package version.
"""
import copy
import glob
import json
import os
import uuid

PACKAGE_CACHE = os.path.join("Library", "PackageCache")
OUT = os.path.join("Assets", "Game", "Art", "Shaders")

_decoder = json.JSONDecoder()


def load_multi_json(path):
    text = open(path, encoding="utf-8").read()
    i, objs = 0, []
    while i < len(text):
        while i < len(text) and text[i].isspace():
            i += 1
        if i >= len(text):
            break
        obj, i = _decoder.raw_decode(text, i)
        objs.append(obj)
    return [o for o in objs if "m_Type" in o]


def collect_prototypes():
    """First instance of every node/block type found in version-3 sample graphs."""
    nodes, blocks, subtargets = {}, {}, {}
    for path in sorted(glob.glob(os.path.join(PACKAGE_CACHE, "**", "*.shadergraph"), recursive=True)):
        try:
            objs = load_multi_json(path)
        except (ValueError, UnicodeDecodeError):
            continue
        graph = [o for o in objs if o["m_Type"] == "UnityEditor.ShaderGraph.GraphData"]
        if not graph or graph[0].get("m_SGVersion") != 3:
            continue
        by_id = {o["m_ObjectId"]: o for o in objs if "m_ObjectId" in o}
        for o in objs:
            short = o["m_Type"].split(".")[-1]
            slots = [by_id[s["m_Id"]] for s in o.get("m_Slots", []) if s["m_Id"] in by_id]
            if short == "BlockNode":
                blocks.setdefault(o["m_SerializedDescriptor"], (o, slots))
            elif short.endswith("SubTarget") and "Universal" in o["m_Type"]:
                subtargets.setdefault(short, o)
            elif short.endswith("Node"):
                nodes.setdefault(short, (o, slots))
    return nodes, blocks, subtargets


NODES, BLOCKS, SUBTARGETS = collect_prototypes()


def new_id():
    return uuid.uuid4().hex


class Node:
    def __init__(self, graph, obj, slots):
        self.graph = graph
        self.obj = obj
        self.slots = {s["m_Id"]: s for s in slots}

    def set(self, slot_id, value):
        """Set the inline (unconnected) value of an input slot."""
        slot = self.slots[slot_id]
        current = slot["m_Value"]
        if isinstance(current, dict) and "e00" in current:
            for key in ("e00", "e01", "e02", "e03"):
                current[key] = float(value)
        elif isinstance(current, dict):
            values = value if isinstance(value, (list, tuple)) else [value] * len(current)
            for key, v in zip(["x", "y", "z", "w"], values):
                if key in current:
                    current[key] = float(v)
        else:
            slot["m_Value"] = float(value)
        return self


class Graph:
    def __init__(self, path_in_menu):
        self.objects = []
        self.nodes = []
        self.edges = []
        self.properties = []
        self.vertex_blocks = []
        self.fragment_blocks = []
        self.path_in_menu = path_in_menu
        self.target = None

    # --- graph pieces ----------------------------------------------------

    def _register(self, obj):
        self.objects.append(obj)
        return obj

    def node(self, type_name, x, y, **fields):
        proto, proto_slots = NODES[type_name]
        obj = copy.deepcopy(proto)
        obj["m_ObjectId"] = new_id()
        obj["m_Group"] = {"m_Id": ""}
        obj["m_DrawState"] = {"m_Expanded": True, "m_Position": {
            "serializedVersion": "2", "x": float(x), "y": float(y), "width": 160.0, "height": 120.0}}
        obj["m_PreviewExpanded"] = False
        obj.update(fields)
        slots = []
        for s in proto_slots:
            s = copy.deepcopy(s)
            s["m_ObjectId"] = new_id()
            slots.append(s)
        obj["m_Slots"] = [{"m_Id": s["m_ObjectId"]} for s in slots]
        self._register(obj)
        for s in slots:
            self._register(s)
        self.nodes.append(obj)
        return Node(self, obj, slots)

    def block(self, descriptor, vertex=False):
        proto, proto_slots = BLOCKS[descriptor]
        obj = copy.deepcopy(proto)
        obj["m_ObjectId"] = new_id()
        slots = []
        for s in proto_slots:
            s = copy.deepcopy(s)
            s["m_ObjectId"] = new_id()
            slots.append(s)
        obj["m_Slots"] = [{"m_Id": s["m_ObjectId"]} for s in slots]
        self._register(obj)
        for s in slots:
            self._register(s)
        self.nodes.append(obj)
        (self.vertex_blocks if vertex else self.fragment_blocks).append(obj["m_ObjectId"])
        return Node(self, obj, slots)

    def _property(self, type_name, version, name, reference, extra):
        prop = {
            "m_SGVersion": version,
            "m_Type": "UnityEditor.ShaderGraph.Internal." + type_name,
            "m_ObjectId": new_id(),
            "m_Guid": {"m_GuidSerialized": str(uuid.uuid4())},
            "m_Name": name,
            "m_DefaultRefNameVersion": 1,
            "m_RefNameGeneratedByDisplayName": name,
            "m_DefaultReferenceName": reference,
            "m_OverrideReferenceName": "",
            "m_GeneratePropertyBlock": True,
            "m_UseCustomSlotLabel": False,
            "m_CustomSlotLabel": "",
            "m_DismissedVersion": 0,
            "m_Precision": 0,
            "overrideHLSLDeclaration": False,
            "hlslDeclarationOverride": 0,
            "m_Hidden": False,
        }
        prop.update(extra)
        self._register(prop)
        self.properties.append(prop)
        return prop

    def float_property(self, name, reference, default, slider=None):
        extra = {"m_Value": float(default), "m_FloatType": 1 if slider else 0,
                 "m_RangeValues": {"x": float(slider[0]) if slider else 0.0, "y": float(slider[1]) if slider else 1.0}}
        return self._property("Vector1ShaderProperty", 1, name, reference, extra)

    def color_property(self, name, reference, rgba, hdr=False):
        extra = {"m_Value": {"r": rgba[0], "g": rgba[1], "b": rgba[2], "a": rgba[3]},
                 "isMainColor": False, "m_ColorMode": 1 if hdr else 0}
        return self._property("ColorShaderProperty", 3, name, reference, extra)

    def prop(self, prop, x, y):
        """Place a Property node referencing a blackboard property."""
        proto, _ = NODES["PropertyNode"]
        obj = copy.deepcopy(proto)
        obj["m_ObjectId"] = new_id()
        obj["m_DrawState"] = {"m_Expanded": True, "m_Position": {
            "serializedVersion": "2", "x": float(x), "y": float(y), "width": 150.0, "height": 34.0}}
        obj["m_Property"] = {"m_Id": prop["m_ObjectId"]}
        is_color = prop["m_Type"].endswith("ColorShaderProperty")
        slot = {
            "m_SGVersion": 0,
            "m_Type": "UnityEditor.ShaderGraph." + ("Vector4MaterialSlot" if is_color else "Vector1MaterialSlot"),
            "m_ObjectId": new_id(), "m_Id": 0, "m_DisplayName": prop["m_Name"], "m_SlotType": 1,
            "m_Hidden": False, "m_ShaderOutputName": "Out", "m_StageCapability": 3,
            "m_Value": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 0.0} if is_color else 0.0,
            "m_DefaultValue": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 0.0} if is_color else 0.0,
            "m_Labels": [],
        }
        obj["m_Slots"] = [{"m_Id": slot["m_ObjectId"]}]
        self._register(obj)
        self._register(slot)
        self.nodes.append(obj)
        return Node(self, obj, [slot])

    def connect(self, src, src_slot, dst, dst_slot):
        self.edges.append({
            "m_OutputSlot": {"m_Node": {"m_Id": src.obj["m_ObjectId"]}, "m_SlotId": src_slot},
            "m_InputSlot": {"m_Node": {"m_Id": dst.obj["m_ObjectId"]}, "m_SlotId": dst_slot},
        })

    # --- math helpers (each returns (node, output slot id)) -------------

    def binary(self, kind, a, b, x, y):
        """kind: AddNode, SubtractNode, MultiplyNode ... a/b are (node, slot) tuples or floats."""
        n = self.node(kind, x, y)
        for slot_id, operand in ((0, a), (1, b)):
            if isinstance(operand, tuple):
                self.connect(operand[0], operand[1], n, slot_id)
            else:
                n.set(slot_id, operand)
        return n, 2

    def unary(self, kind, a, x, y):
        n = self.node(kind, x, y)
        self.connect(a[0], a[1], n, 0)
        return n, 1

    # --- targets and output ---------------------------------------------

    def set_target(self, lit, surface_transparent=False, alpha_clip=False, render_both=False,
                   cast_shadows=True, additive=False):
        sub = copy.deepcopy(SUBTARGETS["UniversalLitSubTarget" if lit else "UniversalUnlitSubTarget"])
        sub["m_ObjectId"] = new_id()
        target = {
            "m_SGVersion": 1,
            "m_Type": "UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget",
            "m_ObjectId": new_id(),
            "m_Datas": [],
            "m_ActiveSubTarget": {"m_Id": sub["m_ObjectId"]},
            "m_AllowMaterialOverride": False,
            "m_SurfaceType": 1 if surface_transparent else 0,
            "m_ZTestMode": 4,
            "m_ZWriteControl": 0,
            "m_AlphaMode": 2 if additive else 0,
            "m_RenderFace": 0 if render_both else 2,
            "m_AlphaClip": alpha_clip,
            "m_CastShadows": cast_shadows,
            "m_ReceiveShadows": True,
            "m_DisableTint": False,
            "m_AdditionalMotionVectorMode": 0,
            "m_AlembicMotionVectors": False,
            "m_SupportsLODCrossFade": False,
            "m_CustomEditorGUI": "",
            "m_SupportVFX": False,
        }
        self._register(sub)
        self._register(target)
        self.target = target

    def write(self, filename):
        category = {"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.CategoryData",
                    "m_ObjectId": new_id(), "m_Name": "",
                    "m_ChildObjectList": [{"m_Id": p["m_ObjectId"]} for p in self.properties]}
        graph = {
            "m_SGVersion": 3,
            "m_Type": "UnityEditor.ShaderGraph.GraphData",
            "m_ObjectId": new_id(),
            "m_Properties": [{"m_Id": p["m_ObjectId"]} for p in self.properties],
            "m_Keywords": [],
            "m_Dropdowns": [],
            "m_CategoryData": [{"m_Id": category["m_ObjectId"]}],
            "m_Nodes": [{"m_Id": n["m_ObjectId"]} for n in self.nodes],
            "m_GroupDatas": [],
            "m_StickyNoteDatas": [],
            "m_Edges": self.edges,
            "m_VertexContext": {"m_Position": {"x": 600.0, "y": -300.0},
                                "m_Blocks": [{"m_Id": b} for b in self.vertex_blocks]},
            "m_FragmentContext": {"m_Position": {"x": 600.0, "y": 100.0},
                                  "m_Blocks": [{"m_Id": b} for b in self.fragment_blocks]},
            "m_PreviewData": {"serializedMesh": {"m_SerializedMesh": "{\"mesh\":{\"instanceID\":0}}", "m_Guid": ""},
                              "preventRotation": False},
            "m_Path": self.path_in_menu,
            "m_GraphPrecision": 1,
            "m_PreviewMode": 2,
            "m_OutputNode": {"m_Id": ""},
            "m_SubDatas": [],
            "m_ActiveTargets": [{"m_Id": self.target["m_ObjectId"]}],
        }
        parts = [graph, category] + self.objects
        os.makedirs(OUT, exist_ok=True)
        with open(os.path.join(OUT, filename), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n\n".join(json.dumps(p, indent=4) for p in parts))
            f.write("\n\n")
        print("  wrote", filename, f"({len(self.nodes)} nodes, {len(self.edges)} edges)")


def standard_vertex_blocks(graph):
    pos = graph.block("VertexDescription.Position", vertex=True)
    graph.block("VertexDescription.Normal", vertex=True)
    graph.block("VertexDescription.Tangent", vertex=True)
    return pos


# ====================================================================== graphs

def build_wisdom_veil():
    """Iridescent soap-bubble veil with swirling thin-film colours, a target
    highlight pulse, a vertex wobble and a noise dissolve with a glowing edge.
    Opaque + alpha clip on purpose: nothing behind the veil can show through."""
    g = Graph("Beneath the Veil")
    g.set_target(lit=False, alpha_clip=True, render_both=True, cast_shadows=False)

    base_tint = g.color_property("Base Tint", "_BaseTint", (0.45, 0.36, 0.78, 1.0), hdr=True)
    iris_strength = g.float_property("Iridescence Strength", "_IridescenceStrength", 0.75, (0, 1))
    iris_scale = g.float_property("Iridescence Scale", "_IridescenceScale", 0.6, (0, 3))
    swirl_speed = g.float_property("Swirl Speed", "_SwirlSpeed", 0.08)
    fresnel_power = g.float_property("Fresnel Power", "_FresnelPower", 1.6)
    brightness = g.float_property("Brightness", "_Brightness", 1.4)
    dissolve = g.float_property("Dissolve", "_Dissolve", 0.0, (0, 1))
    edge_color = g.color_property("Dissolve Edge Color", "_EdgeColor", (4.0, 2.4, 1.6, 1.0), hdr=True)
    edge_width = g.float_property("Dissolve Edge Width", "_EdgeWidth", 0.08, (0, 0.3))
    highlight = g.float_property("Highlight", "_Highlight", 0.0, (0, 1))
    highlight_color = g.color_property("Highlight Color", "_HighlightColor", (1.4, 1.0, 0.7, 1.0), hdr=True)
    wobble = g.float_property("Wobble Amount", "_WobbleAmount", 0.025, (0, 0.2))

    # --- swirling noise -------------------------------------------------
    uv = g.node("UVNode", -2200, 0)
    time = g.node("TimeNode", -2200, 200)
    speed = g.prop(swirl_speed, -2200, 380)
    t_scaled = g.binary("MultiplyNode", (time, 0), (speed, 0), -2000, 260)
    t_neg = g.binary("MultiplyNode", t_scaled, -0.7, -2000, 400)

    tile_a = g.node("TilingAndOffsetNode", -1800, 0).set(1, (1.2, 0.8))
    g.connect(uv, 0, tile_a, 0)
    g.connect(t_scaled[0], t_scaled[1], tile_a, 2)
    noise_a = g.node("NoiseNode", -1600, 0).set(1, 7.0)
    g.connect(tile_a, 3, noise_a, 0)

    tile_b = g.node("TilingAndOffsetNode", -1800, 220).set(1, (0.7, 1.6))
    g.connect(uv, 0, tile_b, 0)
    g.connect(t_neg[0], t_neg[1], tile_b, 2)
    noise_b = g.node("GradientNoiseNode", -1600, 220).set(1, 4.0)
    g.connect(tile_b, 3, noise_b, 0)

    swirl = g.binary("AddNode", (noise_a, 2), (noise_b, 2), -1400, 100)

    # --- thin-film hue: cosine palette driven by swirl + fresnel + time ---
    fresnel_p = g.prop(fresnel_power, -1600, 460)
    fresnel = g.node("FresnelNode", -1400, 460)
    g.connect(fresnel_p, 0, fresnel, 2)
    iris_s = g.prop(iris_scale, -1400, 300)
    hue_from_swirl = g.binary("MultiplyNode", swirl, (iris_s, 0), -1200, 150)
    hue_from_fresnel = g.binary("MultiplyNode", (fresnel, 3), 1.3, -1200, 400)
    slow_time = g.binary("MultiplyNode", (time, 0), 0.03, -1200, 560)
    hue_a = g.binary("AddNode", hue_from_swirl, hue_from_fresnel, -1000, 250)
    hue_t = g.binary("AddNode", hue_a, slow_time, -850, 300)
    phase = g.node("Vector3Node", -850, 480).set(1, 0.0).set(2, 0.33).set(3, 0.67)
    hue_rgb = g.binary("AddNode", hue_t, (phase, 0), -700, 300)
    hue_rad = g.binary("MultiplyNode", hue_rgb, 6.2831853, -550, 300)
    cos = g.unary("CosineNode", hue_rad, -400, 300)
    cos_half = g.binary("MultiplyNode", cos, 0.5, -250, 300)
    rainbow = g.binary("AddNode", cos_half, 0.5, -100, 300)

    tint = g.prop(base_tint, -400, 120)
    tinted_rainbow = g.binary("MultiplyNode", rainbow, (tint, 0), 50, 300)
    strength = g.prop(iris_strength, 50, 460)
    iris = g.node("LerpNode", 220, 200)
    g.connect(tint, 0, iris, 0)
    g.connect(tinted_rainbow[0], tinted_rainbow[1], iris, 1)
    g.connect(strength, 0, iris, 2)

    # Brighter, soapier rim; darker swirling centre.
    bright = g.prop(brightness, 50, 600)
    rim = g.binary("MultiplyNode", (fresnel, 3), (bright, 0), 220, 560)
    rim_plus = g.binary("AddNode", rim, 0.45, 380, 560)
    swirl_shade = g.binary("MultiplyNode", (noise_a, 2), 0.5, 220, 700)
    shade = g.binary("AddNode", swirl_shade, 0.6, 380, 700)
    lighting = g.binary("MultiplyNode", rim_plus, shade, 540, 620)
    veil_color = g.binary("MultiplyNode", (iris, 3), lighting, 700, 300)

    # --- target highlight pulse ---
    hl = g.prop(highlight, 380, 860)
    hl_color = g.prop(highlight_color, 380, 940)
    pulse = g.binary("MultiplyNode", (time, 1), 0.35, 540, 900)
    pulse_bias = g.binary("AddNode", pulse, 0.65, 700, 900)
    hl_amount = g.binary("MultiplyNode", (hl, 0), pulse_bias, 860, 880)
    hl_rgb = g.binary("MultiplyNode", (hl_color, 0), hl_amount, 1000, 880)
    color_hl = g.binary("AddNode", veil_color, hl_rgb, 1150, 400)

    # --- dissolve ---
    dissolve_noise = g.node("NoiseNode", -400, 1100).set(1, 22.0)
    g.connect(uv, 0, dissolve_noise, 0)
    dissolve_p = g.prop(dissolve, -400, 1280)
    distance_to_edge = g.binary("SubtractNode", (dissolve_noise, 2), (dissolve_p, 0), -200, 1150)
    edge_w = g.prop(edge_width, -200, 1300)
    edge_band = g.node("SmoothstepNode", 0, 1150).set(0, 0.0)
    g.connect(edge_w, 0, edge_band, 1)
    g.connect(distance_to_edge[0], distance_to_edge[1], edge_band, 2)
    edge = g.unary("OneMinusNode", (edge_band, 3), 180, 1150)
    dissolving = g.binary("MultiplyNode", (dissolve_p, 0), 25.0, 180, 1300)
    dissolving_sat = g.unary("SaturateNode", dissolving, 340, 1300)
    edge_amount = g.binary("MultiplyNode", edge, dissolving_sat, 500, 1200)
    edge_c = g.prop(edge_color, 500, 1350)
    edge_rgb = g.binary("MultiplyNode", (edge_c, 0), edge_amount, 680, 1250)
    final_color = g.binary("AddNode", color_hl, edge_rgb, 1300, 600)

    # --- vertex wobble along the (object space) normal ---
    position = g.node("PositionNode", -400, -500, m_Space=0)
    split = g.node("SplitNode", -220, -500)
    g.connect(position, 0, split, 0)
    wave_y = g.binary("MultiplyNode", (split, 2), 2.7, -40, -540)
    wave_x = g.binary("MultiplyNode", (split, 1), 1.9, -40, -420)
    wave_t = g.binary("MultiplyNode", (time, 0), 1.2, -40, -300)
    wave_a = g.binary("AddNode", wave_y, wave_x, 120, -480)
    wave_b = g.binary("AddNode", wave_a, wave_t, 260, -420)
    sine = g.unary("SineNode", wave_b, 400, -420)
    wob = g.prop(wobble, 400, -300)
    offset_len = g.binary("MultiplyNode", sine, (wob, 0), 540, -400)
    normal = g.node("NormalVectorNode", 540, -260, m_Space=0)
    offset = g.binary("MultiplyNode", (normal, 0), offset_len, 680, -360)
    moved = g.binary("AddNode", (position, 0), offset, 820, -420)

    pos_block = standard_vertex_blocks(g)
    g.connect(moved[0], moved[1], pos_block, 0)

    base_color = g.block("SurfaceDescription.BaseColor")
    g.connect(final_color[0], final_color[1], base_color, 0)
    alpha = g.block("SurfaceDescription.Alpha")
    # Alpha = noise, threshold = dissolve: at 0 nothing is clipped, at 1 everything is.
    g.connect(dissolve_noise, 2, alpha, 0)
    clip = g.block("SurfaceDescription.AlphaClipThreshold")
    dissolve_bias = g.binary("MultiplyNode", (dissolve_p, 0), 1.02, 1000, 1350)
    g.connect(dissolve_bias[0], dissolve_bias[1], clip, 0)
    g.write("SG_WisdomVeil.shadergraph")


def build_magic_emissive():
    """Lit stone/crystal surface with a pulsing emission and a Fresnel rim.
    Used for crystals, gem glows, engravings and monument crystals."""
    g = Graph("Beneath the Veil")
    g.set_target(lit=True)

    base = g.color_property("Base Color", "_BaseColor", (0.3, 0.25, 0.4, 1.0))
    smooth = g.float_property("Smoothness", "_Smoothness", 0.6, (0, 1))
    emission = g.color_property("Emission Color", "_EmissionColor", (0.8, 0.5, 1.0, 1.0), hdr=True)
    strength = g.float_property("Emission Strength", "_EmissionStrength", 1.0)
    pulse_speed = g.float_property("Pulse Speed", "_PulseSpeed", 1.2)
    pulse_amount = g.float_property("Pulse Amount", "_PulseAmount", 0.25, (0, 1))
    rim_power = g.float_property("Rim Power", "_RimPower", 3.0)
    rim_strength = g.float_property("Rim Strength", "_RimStrength", 0.8)

    time = g.node("TimeNode", -1200, 300)
    speed = g.prop(pulse_speed, -1200, 480)
    phase = g.binary("MultiplyNode", (time, 0), (speed, 0), -1000, 350)
    wave = g.unary("SineNode", phase, -850, 350)
    wave01 = g.binary("MultiplyNode", wave, 0.5, -700, 350)
    wave01b = g.binary("AddNode", wave01, 0.5, -550, 350)
    amount = g.prop(pulse_amount, -700, 500)
    dip = g.binary("MultiplyNode", wave01b, (amount, 0), -400, 400)
    factor = g.unary("OneMinusNode", dip, -250, 400)

    e_col = g.prop(emission, -400, 200)
    e_str = g.prop(strength, -400, 120)
    e_base = g.binary("MultiplyNode", (e_col, 0), (e_str, 0), -200, 200)
    e_pulsed = g.binary("MultiplyNode", e_base, factor, -50, 260)

    r_pow = g.prop(rim_power, -400, 620)
    fres = g.node("FresnelNode", -200, 620)
    g.connect(r_pow, 0, fres, 2)
    r_str = g.prop(rim_strength, -200, 780)
    rim = g.binary("MultiplyNode", (fres, 3), (r_str, 0), 0, 680)
    rim_rgb = g.binary("MultiplyNode", e_base, rim, 150, 600)
    total = g.binary("AddNode", e_pulsed, rim_rgb, 300, 400)

    standard_vertex_blocks(g)
    bc = g.block("SurfaceDescription.BaseColor")
    g.connect(g.prop(base, 300, 0), 0, bc, 0)
    g.block("SurfaceDescription.NormalTS")
    g.block("SurfaceDescription.Metallic")
    sm = g.block("SurfaceDescription.Smoothness")
    g.connect(g.prop(smooth, 300, 100), 0, sm, 0)
    em = g.block("SurfaceDescription.Emission")
    g.connect(total[0], total[1], em, 0)
    g.block("SurfaceDescription.Occlusion")
    g.write("SG_MagicEmissive.shadergraph")


def build_dream_haze():
    """Soft scrolling transparent haze with a circular falloff.
    Used for the dark fog obscuring Floor 21 and for local mist layers."""
    g = Graph("Beneath the Veil")
    g.set_target(lit=False, surface_transparent=True, render_both=True, cast_shadows=False)

    color = g.color_property("Haze Color", "_HazeColor", (0.08, 0.05, 0.15, 1.0), hdr=True)
    density = g.float_property("Density", "_Density", 1.2)
    scroll = g.float_property("Scroll Speed", "_ScrollSpeed", 0.02)
    scale = g.float_property("Noise Scale", "_NoiseScale", 6.0)
    softness = g.float_property("Edge Softness", "_EdgeSoftness", 0.25, (0.01, 0.5))

    uv = g.node("UVNode", -1400, 0)
    time = g.node("TimeNode", -1400, 200)
    sp = g.prop(scroll, -1400, 380)
    t1 = g.binary("MultiplyNode", (time, 0), (sp, 0), -1200, 250)
    t2 = g.binary("MultiplyNode", t1, -0.6, -1200, 400)
    sc = g.prop(scale, -1200, 550)
    sc_half = g.binary("MultiplyNode", (sc, 0), 0.45, -1000, 560)

    o1 = g.node("TilingAndOffsetNode", -1000, 0)
    g.connect(uv, 0, o1, 0)
    g.connect(t1[0], t1[1], o1, 2)
    n1 = g.node("NoiseNode", -800, 0)
    g.connect(o1, 3, n1, 0)
    g.connect(sc, 0, n1, 1)

    o2 = g.node("TilingAndOffsetNode", -1000, 250)
    g.connect(uv, 0, o2, 0)
    g.connect(t2[0], t2[1], o2, 2)
    n2 = g.node("GradientNoiseNode", -800, 250)
    g.connect(o2, 3, n2, 0)
    g.connect(sc_half[0], sc_half[1], n2, 1)

    noise = g.binary("AddNode", (n1, 2), (n2, 2), -600, 120)
    noise_half = g.binary("MultiplyNode", noise, 0.5, -450, 120)

    center = g.node("Vector3Node", -800, 600).set(1, 0.5).set(2, 0.5).set(3, 0.0)
    dist = g.node("DistanceNode", -600, 500)
    g.connect(uv, 0, dist, 0)
    g.connect(center, 0, dist, 1)
    soft = g.prop(softness, -600, 700)
    inner = g.binary("SubtractNode", 0.5, (soft, 0), -450, 650)
    fade_in = g.node("SmoothstepNode", -300, 550).set(1, 0.5)
    g.connect(inner[0], inner[1], fade_in, 0)
    g.connect(dist, 2, fade_in, 2)
    fade = g.unary("OneMinusNode", (fade_in, 3), -150, 550)

    dens = g.prop(density, -300, 300)
    a1 = g.binary("MultiplyNode", noise_half, fade, 0, 300)
    a2 = g.binary("MultiplyNode", a1, (dens, 0), 150, 300)
    col = g.prop(color, 150, 0)
    split = g.node("SplitNode", 300, 100)
    g.connect(col, 0, split, 0)
    a3 = g.binary("MultiplyNode", a2, (split, 4), 300, 300)
    alpha_val = g.unary("SaturateNode", a3, 450, 300)

    standard_vertex_blocks(g)
    bc = g.block("SurfaceDescription.BaseColor")
    g.connect(col, 0, bc, 0)
    al = g.block("SurfaceDescription.Alpha")
    g.connect(alpha_val[0], alpha_val[1], al, 0)
    g.write("SG_DreamHaze.shadergraph")


if __name__ == "__main__":
    print("Generating Shader Graphs ...")
    build_wisdom_veil()
    build_magic_emissive()
    build_dream_haze()
