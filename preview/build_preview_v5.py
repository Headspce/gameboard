#!/usr/bin/env python3
"""Blender preview stand-in for the GameBoard Unity scene (v5).

Mirrors Assets/Editor/BuildGameBoardScene.cs parameters:
  - Pale slab 10 x 1 x 6.6, top at height 0 (fully 3D, as before).
  - Four landing spaces (LandingSpace_1..4) near the four corners, now
    FLAT paper-style discs lying on the board top (Tyler's Nov 22, 2026
    flat-vs-3D split): two stacked flat ovals per space — a full-
    footprint dark red lip disc (0.012 thick) and an 84% light red
    centre disc (0.008 thick) — total height ~0.02, flat-shaded,
    nearly opaque red, oval plan 1.15 x 0.80. No tiers, no bevels:
    they read as stickers on the 3D board.
  - The drake on the front-left landing space (LandingSpace_3), Paper
    Mario style: NO 3D model — a flat plane textured with the sliced
    pixel-art south view (Assets/Sprites/directions/drake_S.png, with
    alpha), standing on the space top (now just 0.02 up), facing the
    camera with a slight ~20 degree yaw so its paper thinness reads,
    plus a soft dark blob shadow disc on the board under it.
  - Clouds backdrop: Assets/Textures/clouds.png on one large plane.
  - Camera matching the Unity camera (0, 6.8, -11.8) FOV 40 looking at
    (0, -0.2, 0): ~31 degrees elevation, straight-on front, centred,
    elevated — top face and front face both visible, as in the sketch.

Axis mapping Unity -> Blender: (x, y, z) -> (x, -z, y). Blender is Z-up,
so the Unity board top (y=0) is Blender z=0 and the camera sits at
Blender (0, 11.8, 6.8).

Run:
  blender -b -noaudio --python preview/build_preview_v5.py
Output: preview/preview-blender-v5.png (1280x720, Cycles CPU, 48 samples)
"""
import math
import os

import bpy
from mathutils import Quaternion, Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CLOUDS = os.path.join(ROOT, "Assets", "Textures", "clouds.png")
DRAKE_S = os.path.join(ROOT, "Assets", "Sprites", "directions", "drake_S.png")
OUT = os.path.join(ROOT, "preview", "preview-blender-v5.png")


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


def add_flat_disc(name, radius, depth, loc, oval, mat):
    """A landing-space sticker disc: a cylinder with NO bevel, so its
    edge stays knife-flat and the disc reads as paper, not a puck."""
    bpy.ops.mesh.primitive_cylinder_add(
        vertices=48, radius=radius, depth=depth, location=loc
    )
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = (oval[0], oval[1], 1.0)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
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
    # Flat sticker discs: nearly opaque, fully rough, no gloss — they
    # should read as flat red paper on the board, not shaded 3D pucks.
    lip_mat = principled("LandingLipRed", (0.72, 0.05, 0.05), alpha=0.95, roughness=1.0)
    centre_mat = principled("LandingCentreRed", (1.0, 0.38, 0.38), alpha=0.97, roughness=1.0)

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
    # Flat sticker discs: (suffix, footprint fraction, thickness,
    # centre height, material) — a dark lip disc under a light centre
    # disc, total height 0.02, mirroring the Unity sticker texture's
    # lip ring + light centre.
    discs = [
        ("Lip", 1.00, 0.012, 0.006, lip_mat),
        ("Centre", 0.84, 0.008, 0.016, centre_mat),
    ]
    oval = (1.15, 0.80)  # group oval scale, Blender (x, y)
    for i, (ux, uz) in enumerate(space_positions, start=1):
        bx, by = ux, -uz
        for suffix, fraction, depth, center_z, mat in discs:
            add_flat_disc(
                f"LandingSpace_{i}_{suffix}",
                radius=0.5 * fraction,
                depth=depth,
                loc=(bx, by, center_z),
                oval=oval,
                mat=mat,
            )

    # --- The drake (player character) on LandingSpace_3, front-left:
    # Unity (-3.4, z=1.1), standing on the space top (0.02 now that the
    # spaces are flat discs). Blender root: (-3.4, -1.1, 0.02). Paper
    # Mario style: a single flat plane textured with the sliced south
    # view (drake_S.png, alpha), feet on the space top, facing the
    # camera with a ~20 degree yaw offset so the sheet's thinness
    # reads. The S texture is 301x529 px; at the Unity build's 0.95-unit
    # standing height the plane is 0.54 wide.
    drake_img = bpy.data.images.load(DRAKE_S)
    paper_mat = bpy.data.materials.new("DrakePaperMat")
    paper_mat.use_nodes = True
    pnodes = paper_mat.node_tree.nodes
    plinks = paper_mat.node_tree.links
    ptex = pnodes.new("ShaderNodeTexImage")
    ptex.image = drake_img
    ptex.interpolation = "Closest"  # crisp pixels, no smoothing
    pbsdf = pnodes["Principled BSDF"]
    pbsdf.inputs["Roughness"].default_value = 0.9
    plinks.new(ptex.outputs["Color"], pbsdf.inputs["Base Color"])
    plinks.new(ptex.outputs["Alpha"], pbsdf.inputs["Alpha"])
    try:
        paper_mat.surface_render_method = "DITHERED"
    except Exception:
        pass

    bpy.ops.mesh.primitive_plane_add(location=(-3.4, -1.1, 0.02 + 0.475))
    paper = bpy.context.active_object
    paper.name = "DrakeSprite"
    paper.dimensions = (0.54, 0.95, 0.0)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    # Face the camera (Blender (0, 11.8, 6.8)) with an extra ~20 degrees
    # of yaw around world Z-up, so the flat sheet reads as paper.
    to_cam = Vector((0.0, 11.8, 6.8)) - paper.location
    to_cam.z = 0.0
    to_cam.normalize()
    facing = to_cam.copy()
    facing.rotate(Quaternion((0.0, 0.0, 1.0), math.radians(20)))
    paper.rotation_euler = facing.to_track_quat("Z", "Y").to_euler()
    paper.data.materials.append(paper_mat)

    # Blob shadow: flat dark translucent disc on the space top under
    # the drake (mirrors the Unity DrakeBlobShadow, 0.7 across). The
    # space top is at 0.02 now, so the shadow sits just above it.
    shadow_mat = principled("DrakeBlobShadowMat", (0.0, 0.0, 0.0), alpha=0.3, roughness=1.0)
    add_cylinder_tier("DrakeBlobShadow", 0.35, 0.02, (-3.4, -1.1, 0.03), (1.0, 1.0), shadow_mat)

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
