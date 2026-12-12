"""Flat-colour materials. Colours were sampled from reference/turnaround.jpg
(each painted region, nudged to the lit tone because the toon shader darkens
them for the shadow band) and then corrected by eye against the reference."""
import bpy

# name: (sRGB hex, roughness, metallic, emission strength)
PALETTE = {
    "CW_Skin":       ("#EBCBA6", 0.8, 0.0, 0.0),
    "CW_Hair":       ("#4B3521", 0.8, 0.0, 0.0),
    "CW_CloakGreen": ("#48593A", 0.9, 0.0, 0.0),   # outside of the cloak, deep moss
    "CW_CloakInner": ("#243223", 0.9, 0.0, 0.0),   # lining / inside of the hood
    "CW_CloakRim":   ("#6C774E", 0.9, 0.0, 0.0),   # worn, lighter band along the hood opening
    "CW_Tunic":      ("#673C1B", 0.8, 0.0, 0.0),
    "CW_Trim":       ("#3C2110", 0.8, 0.0, 0.0),
    "CW_Trousers":   ("#4C392A", 0.9, 0.0, 0.0),
    "CW_Boots":      ("#2B2620", 0.7, 0.0, 0.0),
    "CW_Leather":    ("#57301A", 0.7, 0.0, 0.0),
    "CW_Metal":      ("#8F8B80", 0.4, 1.0, 0.0),
    "CW_Wood":       ("#7B4B26", 0.8, 0.0, 0.0),
    "CW_Crystal":    ("#F6B83A", 0.3, 0.0, 3.0),
    "CW_EyeWhite":   ("#F5EEE3", 0.6, 0.0, 0.0),
    "CW_EyeDark":    ("#2A1A10", 0.6, 0.0, 0.0),
    "CW_Lips":       ("#B0655A", 0.7, 0.0, 0.0),
}

# single-layer cloth: rendered on both sides; value = the material whose colour the back side shows
TWO_SIDED = {"CW_CloakGreen": "CW_CloakInner", "CW_CloakInner": "CW_CloakInner", "CW_CloakRim": "CW_CloakInner"}


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def hex_to_linear(h):
    h = h.lstrip("#")
    return tuple(srgb_to_linear(int(h[i:i + 2], 16) / 255.0) for i in (0, 2, 4))


def hex_to_srgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


def create_materials():
    for name, (hx, rough, metal, emit) in PALETTE.items():
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        lin = hex_to_linear(hx)
        mat.diffuse_color = (*lin, 1.0)
        if mat.node_tree is None:
            mat.use_nodes = True
        bsdf = next((n for n in mat.node_tree.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled"), None)
        if bsdf is None:
            nt = mat.node_tree
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
            out = next((n for n in nt.nodes if n.bl_idname == "ShaderNodeOutputMaterial"), None) \
                or nt.nodes.new("ShaderNodeOutputMaterial")
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        bsdf.inputs["Base Color"].default_value = (*lin, 1.0)
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
        if emit > 0:
            bsdf.inputs["Emission Color"].default_value = (*lin, 1.0)
            bsdf.inputs["Emission Strength"].default_value = emit
        mat.use_backface_culling = name not in TWO_SIDED
