#!/usr/bin/env python3
"""Blender preview stand-in for the GameBoard Unity scene (v3).

Mirrors Assets/Editor/BuildGameBoardScene.cs parameters:
  - Pale slab 10 x 1 x 6.6, top at height 0.
  - Four landing spaces (LandingSpace_1..4) near the four corners, each
    a squat puck with a subtle lip: plinth 100% / main 94% / top 86%
    footprint, heights 0.08 / 0.09 / 0.07 (total 0.24), semi-transparent
    red (darker plinth, lighter top), oval plan 1.15 x 0.80.
  - The placeholder drake on the front-left landing space (LandingSpace_3):
    primitive mallard mirroring the Unity builder — grey ellipsoid body
    (~0.9 long), chestnut breast, green head, yellow bill, white neck
    ring, dark tail, orange feet — facing the camera.
  - Clouds backdrop: Assets/Textures/clouds.png on one large plane.
  - Camera matching the Unity camera (0, 6.8, -11.8) FOV 40 looking at
    (0, -0.2, 0): ~31 degrees elevation, straight-on front, centred,
    elevated — top face and front face both visible, as in the sketch.

Axis mapping Unity -> Blender: (x, y, z) -> (x, -z, y). Blender is Z-up,
so the Unity board top (y=0) is Blender z=0 and the camera sits at
Blender (0, 11.8, 6.8).

Run:
  blender -b -noaudio --python preview/build_preview_v3.py
Output: preview/preview-blender-v3.png (1280x720, Cycles CPU, 48 samples)
"""
import math
import os

import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLOUDS = os.path.join(ROOT, "Assets", "Textures", "clouds.png")
OUT = os.path.join(ROOT, "preview", "preview-blender-v3.png")


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for block in (bpy.data.meshes, bpy.data.curves, bpy.data.cameras, bpy.data.lights):
        pass  # orphan purge below handles leftovers
    bpy.ops.outliner.orphans_purge(do_recursive=True)


def principled(name, color, alpha=1.0, roughness=0.55):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Alpha"].default_value = alpha
    bsdf.inputs["Roughness"].default_value = roughness
    if alpha < 1.0:
        # Cycles reads the Principled Alpha directly; this keeps Eevee honest too.
        try:
            mat.surface_render_method = "DITHERED"
        except Exception:
            pass
    return mat


def add_box(name, dims, loc, mat):
    bpy.ops.mesh.primitive_cube_add(location=loc)
    obj = bpy.context.active_object
    obj.name = name
    obj.dimensions = dims
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if mat:
        obj.data.materials.append(mat)
    return obj


def add_cylinder_tier(name, radius, depth, loc, oval, mat):
    bpy.ops.mesh.primitive_cylinder_add(
        vertices=48, radius=radius, depth=depth, location=loc
    )
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = (oval[0], oval[1], 1.0)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    # Slight bevel so the tier edge reads as rounded, not knife-sharp.
    bevel = obj.modifiers.new("SoftEdge", "BEVEL")
    bevel.width = min(0.018, depth * 0.3)
    bevel.segments = 2
    if mat:
        obj.data.materials.append(mat)
    return obj


def add_sphere(name, dims, loc, mat):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=1.0, location=loc)
    obj = bpy.context.active_object
    obj.name = name
    obj.dimensions = dims
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if mat:
        obj.data.materials.append(mat)
    return obj


def add_ring(name, radius, depth, loc, mat):
    bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=radius, depth=depth, location=loc)
    obj = bpy.context.active_object
    obj.name = name
    if mat:
        obj.data.materials.append(mat)
    return obj


def look_at(obj, target):
    direction = Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def main():
    clear_scene()
    scene = bpy.context.scene

    # --- Materials (matching the Unity builder) ---
    board_mat = principled("BoardMat", (0.93, 0.94, 0.96), roughness=0.85)
    plinth_mat = principled("LandingPlinthRed", (0.72, 0.05, 0.05), alpha=0.5, roughness=0.35)
    main_mat = principled("LandingMainRed", (1.0, 0.08, 0.08), alpha=0.5, roughness=0.35)
    top_mat = principled("LandingTopRed", (1.0, 0.38, 0.38), alpha=0.55, roughness=0.3)

    # --- Board slab: Unity 10(x) x 1(y) x 6.6(z), centre y=-0.5, top y=0.
    # Blender: 10(x) x 6.6(y) x 1(z), centre z=-0.5, top z=0.
    add_box("GameBoard", (10.0, 6.6, 1.0), (0.0, 0.0, -0.5), board_mat)

    # --- Landing spaces: same positions as the Unity builder.
    # Unity (x, z): four corners, front pair wider than back pair.
    # Blender y = -z.
    space_positions = [
        (-2.7, -1.9),
        (2.9, -1.9),
        (-3.4, 1.1),
        (3.6, 1.1),
    ]
    # (suffix, footprint fraction, height, centre height, material)
    tiers = [
        ("Plinth", 1.00, 0.08, 0.040, plinth_mat),
        ("Main", 0.94, 0.09, 0.125, main_mat),
        ("TopInset", 0.86, 0.07, 0.205, top_mat),
    ]
    oval = (1.15, 0.80)  # group oval scale, Blender (x, y)
    for i, (ux, uz) in enumerate(space_positions, start=1):
        bx, by = ux, -uz
        for suffix, fraction, height, center_z, mat in tiers:
            add_cylinder_tier(
                f"LandingSpace_{i}_{suffix}",
                radius=0.5 * fraction,
                depth=height,
                loc=(bx, by, center_z),
                oval=oval,
                mat=mat,
            )

    # --- The drake (placeholder player character) on LandingSpace_3,
    # front-left: Unity (-3.4, z=1.1), standing on the space top (0.24).
    # Blender root: (-3.4, -1.1, 0.24). Built facing Unity -z, which is
    # Blender +y — toward the camera. Part offsets/sizes are the Unity
    # builder's, converted (x, y, z) -> (x, -z, y).
    drake_body = principled("DrakeBody", (0.58, 0.56, 0.53), roughness=0.6)
    drake_breast = principled("DrakeBreast", (0.45, 0.26, 0.16), roughness=0.6)
    drake_head = principled("DrakeHead", (0.04, 0.42, 0.18), roughness=0.4)
    drake_bill = principled("DrakeBill", (0.98, 0.75, 0.10), roughness=0.45)
    drake_ring = principled("DrakeNeckRing", (0.95, 0.95, 0.95), roughness=0.5)
    drake_tail = principled("DrakeTail", (0.25, 0.24, 0.23), roughness=0.6)
    drake_feet = principled("DrakeFeet", (0.95, 0.50, 0.08), roughness=0.5)

    add_sphere("Drake_Body", (0.56, 0.90, 0.50), (-3.4, -1.14, 0.58), drake_body)
    add_sphere("Drake_Breast", (0.40, 0.28, 0.36), (-3.4, -0.80, 0.54), drake_breast)
    tail = add_box("Drake_Tail", (0.24, 0.32, 0.06), (-3.4, -1.58, 0.68), drake_tail)
    tail.rotation_euler = (math.radians(-25), 0.0, 0.0)
    add_ring("Drake_NeckRing", 0.17, 0.07, (-3.4, -0.80, 0.78), drake_ring)
    add_sphere("Drake_Head", (0.38, 0.40, 0.38), (-3.4, -0.76, 0.92), drake_head)
    add_box("Drake_Bill", (0.17, 0.24, 0.05), (-3.4, -0.54, 0.87), drake_bill)
    add_box("Drake_Foot_L", (0.10, 0.18, 0.04), (-3.51, -1.07, 0.26), drake_feet)
    add_box("Drake_Foot_R", (0.10, 0.18, 0.04), (-3.29, -1.07, 0.26), drake_feet)

    # --- Clouds backdrop: one large plane behind the board (Unity far
    # plane at z=+36 -> Blender y=-36), textured once with clouds.png.
    img = bpy.data.images.load(CLOUDS)
    cloud_mat = bpy.data.materials.new("CloudsFarMat")
    cloud_mat.use_nodes = True
    nodes = cloud_mat.node_tree.nodes
    links = cloud_mat.node_tree.links
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = img
    tex.extension = "CLIP"  # Clamp, non-repeating, like the Unity importer
    emission = nodes.new("ShaderNodeEmission")
    emission.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    emission.inputs["Strength"].default_value = 1.0
    links.new(tex.outputs["Color"], emission.inputs["Color"])
    links.new(emission.outputs[0], nodes["Material Output"].inputs["Surface"])

    bpy.ops.mesh.primitive_plane_add(location=(0.0, -36.0, -5.0))
    backdrop = bpy.context.active_object
    backdrop.name = "CloudsFar"
    # Taller than the Unity far plane (72x40) so the stand-in's downward
    # frame edges still land on clouds instead of bare world colour.
    backdrop.dimensions = (88.0, 50.0, 0.0)
    backdrop.rotation_euler = (math.radians(90), 0.0, 0.0)  # face +Y (camera)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    backdrop.data.materials.append(cloud_mat)

    # --- Clouds below the board too (mirrors the Unity scene's near
    # cloud layer): a large horizontal plane under the slab, same texture.
    bpy.ops.mesh.primitive_plane_add(location=(0.0, -6.0, -4.5))
    below = bpy.context.active_object
    below.name = "CloudsBelow"
    below.dimensions = (90.0, 60.0, 0.0)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    below.data.materials.append(cloud_mat)

    # --- Lighting: warm sun + soft sky ambient, like the Unity scene.
    bpy.ops.object.light_add(type="SUN", location=(4.0, -4.0, 8.0))
    sun = bpy.context.active_object
    sun.name = "Sun Light"
    sun.data.energy = 3.0
    sun.data.color = (1.0, 0.95, 0.86)
    sun.rotation_euler = (math.radians(50), 0.0, math.radians(-35))

    world = bpy.data.worlds["World"]
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.58, 0.66, 0.80, 1.0)
    bg.inputs["Strength"].default_value = 0.9

    # --- Camera: Unity (0, 6.8, -11.8) FOV 40 -> Blender (0, 11.8, 6.8),
    # looking at Unity (0, -0.2, 0) -> Blender (0, 0, -0.2).
    bpy.ops.object.camera_add(location=(0.0, 11.8, 6.8))
    cam = bpy.context.active_object
    cam.name = "Main Camera"
    cam.data.angle_y = math.radians(40)  # Unity FOV is vertical: match it exactly
    look_at(cam, (0.0, 0.0, -0.2))
    scene.camera = cam

    # --- Render: Cycles CPU, modest samples.
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.device = "CPU"
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = OUT
    bpy.ops.render.render(write_still=True)
    print("WROTE", OUT)


if __name__ == "__main__":
    main()
