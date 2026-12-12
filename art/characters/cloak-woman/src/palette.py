"""Flat-colour materials. Colours were sampled from reference/turnaround.jpg
(median of each painted region, nudged to the lit tone because the toon
shader darkens them for the shadow band)."""
import bpy

# name: (sRGB hex, roughness, metallic, emission strength)
PALETTE = {
    "CW_Skin":       ("#E9C8A2", 0.8, 0.0, 0.0),
    "CW_Hair":       ("#49341F", 0.8, 0.0, 0.0),
    "CW_CloakGreen": ("#566648", 0.9, 0.0, 0.0),
    "CW_CloakInner": ("#2B3A2A", 0.9, 0.0, 0.0),
    "CW_Tunic":      ("#74481F", 0.8, 0.0, 0.0),
    "CW_Trim":       ("#48290F", 0.8, 0.0, 0.0),
    "CW_Trousers":   ("#5E4937", 0.9, 0.0, 0.0),
    "CW_Boots":      ("#3A332A", 0.7, 0.0, 0.0),
    "CW_Leather":    ("#5F3418", 0.7, 0.0, 0.0),
    "CW_Metal":      ("#8F8B80", 0.4, 1.0, 0.0),
    "CW_Wood":       ("#7B4B26", 0.8, 0.0, 0.0),
    "CW_Crystal":    ("#F6B83A", 0.3, 0.0, 3.0),
    "CW_EyeWhite":   ("#F2E9DA", 0.6, 0.0, 0.0),
    "CW_EyeDark":    ("#2A1A10", 0.6, 0.0, 0.0),
    "CW_Lips":       ("#B9715C", 0.7, 0.0, 0.0),
}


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
        mat.use_backface_culling = True
