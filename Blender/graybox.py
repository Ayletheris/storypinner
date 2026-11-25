"""graybox of the storypinner room: only boxes, cylinders, cones and spheres, real scale (meters).

blender -b -P Blender/graybox.py
  -> Blender/graybox.blend      furnished room + the model kit in a row
  -> Blender/room.blend         just the furnished room (copies of the kit models)
  -> Unity/Assets/Graybox/      Graybox.fbx, Models/*.fbx, RoomShell.fbx, layout.json

blender axes: x = left to right, y = towards the window wall (north), z = up.
room size is a guess, change it with the constants below.

night mode version: a huge empty box, 40 x 80 x 14 m, black everywhere except the area
in front of the window, walls and corners get lost in the dark. its all about the mood: a very big
window (10 x 6 m) to a night sky with moon and stars, moonlight comes in as beams through the fog,
and under it theres the desk with monitor and lamp, the file shelf, curtains, a round rug
and some fairy lights.
"""
import json
import math
import os
import random

import bpy

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BLEND = os.path.join(ROOT, "Blender", "graybox.blend")
ROOM_BLEND = os.path.join(ROOT, "Blender", "room.blend")
FBX = os.path.join(ROOT, "Unity", "Assets", "Graybox", "Graybox.fbx")

ROOM_W, ROOM_D, ROOM_H = 40.0, 80.0, 14.0  # x, y, z
WALL = 0.1
WIN_X0, WIN_X1, WIN_Z0, WIN_Z1 = ROOM_W / 2 - 5.0, ROOM_W / 2 + 5.0, 0.8, 6.8  # window hole in the north wall
DESK_X = (WIN_X0 + WIN_X1) / 2  # desk sits under the window
RUG = (ROOM_W / 2, ROOM_D - 4.0)  # rug center and start spot, 4 m in front of the window

# night mode: dark blue everywhere, cards and strings stay light / glowing
# so you can read them in the dark. same colors (and emission) are in GrayboxSceneBuilder.cs
COLORS = {
    "Wall": (0.02, 0.03, 0.07),
    "Floor": (0.02, 0.03, 0.07),
    "Furniture": (0.09, 0.11, 0.20),
    "Wood": (0.10, 0.09, 0.17),
    "Fabric": (0.08, 0.09, 0.26),
    "Trim": (0.14, 0.18, 0.32),
    "Neon": (0.20, 0.42, 1.00),
    "Plant": (0.08, 0.24, 0.26),
    "Sky": (0.03, 0.06, 0.18),
    "Moon": (0.85, 0.90, 1.00),
    "Glow": (1.00, 0.74, 0.45),
    "Screen": (0.22, 0.42, 0.85),
    "Cover": (0.20, 0.32, 0.56),
    "Card": (0.86, 0.90, 0.98),
    "Accent": (0.30, 0.75, 1.00),
    "Ghost": (0.55, 0.70, 1.00),
    "UI": (0.08, 0.10, 0.20),
    "Marker": (0.25, 0.85, 0.75),
}
EMISSION = {"Neon": 6.0, "Sky": 0.3, "Moon": 4.0, "Glow": 5.0, "Screen": 1.5, "Accent": 2.0, "Ghost": 0.5, "Card": 0.15, "Marker": 0.5}


def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.diffuse_color = (*COLORS[name], 1.0)
        m.use_nodes = True
        bsdf = m.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = (*COLORS[name], 1.0)
        if name in EMISSION:
            bsdf.inputs["Emission Color"].default_value = (*COLORS[name], 1.0)
            bsdf.inputs["Emission Strength"].default_value = EMISSION[name]
    return m


def collection(name):
    c = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(c)
    return c


def finish(obj, name, material, coll):
    obj.name = name
    obj.data.name = name
    obj.data.materials.append(mat(material))
    for c in obj.users_collection:
        c.objects.unlink(obj)
    coll.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    obj.select_set(False)
    return obj


def box(name, size, center, material, coll, rot_z=0.0):
    """box with size (x, y, z) in meters around the given center."""
    bpy.ops.mesh.primitive_cube_add(size=1, location=center, rotation=(0, 0, rot_z))
    bpy.context.object.scale = size
    return finish(bpy.context.object, name, material, coll)


def floor_box(name, x0, y0, w, d, h, material, coll, z0=0.0):
    """box on the floor (or at z0), given by its bottom left corner and size."""
    return box(name, (w, d, h), (x0 + w / 2, y0 + d / 2, z0 + h / 2), material, coll)


def sphere(name, r, center, material, coll, segments=12, rings=8):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=center, segments=segments, ring_count=rings)
    return finish(bpy.context.object, name, material, coll)


def cylinder(name, r, depth, center, material, coll, vertices=24):
    """vertical cylinder (z axis) around the given center."""
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=depth, vertices=vertices, location=center)
    return finish(bpy.context.object, name, material, coll)


def cone(name, r1, r2, depth, center, material, coll, vertices=24):
    """vertical cut cone: r1 at the bottom, r2 at the top (the lamp shade)."""
    bpy.ops.mesh.primitive_cone_add(radius1=r1, radius2=r2, depth=depth, vertices=vertices, location=center)
    return finish(bpy.context.object, name, material, coll)


def join(name, parts):
    """joins several pieces into one object (origin stays on the first piece)."""
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = obj.data.name = name
    obj.select_set(False)
    return obj


def wire(name, a, b, coll, r=0.002, material="Accent"):
    """string between two points: a thin cylinder from a to b."""
    dx, dy, dz = (b[i] - a[i] for i in range(3))
    length = math.sqrt(dx * dx + dy * dy + dz * dz)
    mid = tuple((a[i] + b[i]) / 2 for i in range(3))
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=length, vertices=8, location=mid)
    o = bpy.context.object
    o.rotation_euler = (0, math.acos(dz / length), math.atan2(dy, dx))
    return finish(o, name, material, coll)


def build_shell():
    """room shell and fixed decor (everything thats not its own model in unity) -> Room collection.

    in unity the Sky_* objects dont cast shadows (so moonlight gets through the window)
    and the lights are placed using DeskLamp_Bulb, Sky_Moon, Rug and Ceiling.
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    room = collection("Room")

    # floor, ceiling, walls (with thickness, outside the inner volume)
    floor_box("Floor", 0, 0, ROOM_W, ROOM_D, WALL, "Floor", room, z0=-WALL)
    floor_box("Ceiling", 0, 0, ROOM_W, ROOM_D, WALL, "Wall", room, z0=ROOM_H)
    floor_box("Wall_South", -WALL, -WALL, ROOM_W + 2 * WALL, WALL, ROOM_H, "Wall", room)
    floor_box("Wall_West", -WALL, 0, WALL, ROOM_D, ROOM_H, "Wall", room)
    floor_box("Wall_East", ROOM_W, 0, WALL, ROOM_D, ROOM_H, "Wall", room)
    # the north wall has a real hole for the window: 4 pieces around it
    floor_box("Wall_North_Left", -WALL, ROOM_D, WIN_X0 + WALL, WALL, ROOM_H, "Wall", room)
    floor_box("Wall_North_Right", WIN_X1, ROOM_D, ROOM_W + WALL - WIN_X1, WALL, ROOM_H, "Wall", room)
    floor_box("Wall_North_Below", WIN_X0, ROOM_D, WIN_X1 - WIN_X0, WALL, WIN_Z0, "Wall", room)
    floor_box("Wall_North_Above", WIN_X0, ROOM_D, WIN_X1 - WIN_X0, WALL, ROOM_H - WIN_Z1, "Wall", room, z0=WIN_Z1)

    # window frame, the middle cross and the sill
    f, d = 0.18, WALL + 0.1
    yc = ROOM_D + WALL / 2 - 0.03
    xm, zm = (WIN_X0 + WIN_X1) / 2, (WIN_Z0 + WIN_Z1) / 2
    join("Window_Frame", [
        box("wf", (WIN_X1 - WIN_X0 + 2 * f, d, f), (xm, yc, WIN_Z1 + f / 2), "Trim", room),
        box("wf", (WIN_X1 - WIN_X0 + 2 * f, d, f), (xm, yc, WIN_Z0 - f / 2), "Trim", room),
        box("wf", (f, d, WIN_Z1 - WIN_Z0), (WIN_X0 - f / 2, yc, zm), "Trim", room),
        box("wf", (f, d, WIN_Z1 - WIN_Z0), (WIN_X1 + f / 2, yc, zm), "Trim", room),
        box("wf", (0.1, 0.1, WIN_Z1 - WIN_Z0), (xm, ROOM_D + WALL / 2, zm), "Trim", room),
        box("wf", (WIN_X1 - WIN_X0, 0.1, 0.1), (xm, ROOM_D + WALL / 2, zm + 0.6), "Trim", room),
    ])
    floor_box("Window_Sill", WIN_X0 - 0.3, ROOM_D - 0.2, WIN_X1 - WIN_X0 + 0.6, 0.22, 0.06, "Trim", room,
              z0=WIN_Z0 - 0.08)

    # curtains on both sides of the window, on a rod
    cy = ROOM_D - 0.1
    floor_box("Curtain_L", WIN_X0 - 1.6, cy - 0.06, 1.3, 0.12, WIN_Z1 + 0.5 - 0.05, "Fabric", room, z0=0.05)
    floor_box("Curtain_R", WIN_X1 + 0.3, cy - 0.06, 1.3, 0.12, WIN_Z1 + 0.5 - 0.05, "Fabric", room, z0=0.05)
    bpy.ops.mesh.primitive_cylinder_add(radius=0.03, depth=WIN_X1 - WIN_X0 + 3.6, vertices=12,
                                        location=(xm, cy, WIN_Z1 + 0.55), rotation=(0, math.pi / 2, 0))
    finish(bpy.context.object, "Curtain_Rod", "Trim", room)

    # outside: a sky panel, moon and stars (just whats seen through the window)
    sky_y = ROOM_D + 10.0
    floor_box("Sky_Backdrop", -10.0, sky_y, ROOM_W + 20.0, 0.1, 30.0, "Sky", room, z0=-8.0)
    moon = (xm + 4.0, sky_y - 0.4, WIN_Z1 + 1.5)
    sphere("Sky_Moon", 1.4, moon, "Moon", room, segments=24, rings=16)
    rng = random.Random(7)
    stars = []
    for _ in range(260):
        x, z = rng.uniform(-6.0, ROOM_W + 6.0), rng.uniform(-2.0, 20.0)
        if (x - moon[0]) ** 2 + (z - moon[2]) ** 2 < 4.0:  # not on top of the moon
            continue
        stars.append(sphere("st", rng.uniform(0.03, 0.09), (x, sky_y - 0.1, z), "Moon", room, segments=6, rings=4))
    join("Sky_Stars", stars)

    # fairy lights above the window: bulbs on a hanging cord
    n, x0, x1, top, sag = 50, WIN_X0 - 3.0, WIN_X1 + 3.0, WIN_Z1 + 1.4, 0.9
    pts = []
    for i in range(n):
        u = i / (n - 1)
        pts.append((x0 + (x1 - x0) * u, ROOM_D - 0.04, top - sag * 4 * u * (1 - u)))
    join("StringLights_Bulbs", [sphere("bl", 0.035, (x, y, z - 0.03), "Moon", room, segments=8, rings=6)
                                for x, y, z in pts])
    join("StringLights_Cord", [wire("cd", pts[i], pts[i + 1], room, r=0.003, material="UI") for i in range(n - 1)])

    # round rug in the middle and the start spot on it
    cylinder("Rug_Border", 2.28, 0.006, (*RUG, 0.003), "Trim", room, vertices=64)
    cylinder("Rug", 2.2, 0.01, (*RUG, 0.005), "Fabric", room, vertices=64)
    cylinder("PlayerStart", 0.3, 0.004, (RUG[0], RUG[1] - 0.25, 0.012), "Marker", room)

    # on the desk (the desk is a model at (DESK_X, ROOM_D - 0.36), top at 0.75 m)
    top_z, dx = 0.75, DESK_X - 3.0  # numbers below are for a desk centered at x = 3.0
    floor_box("Monitor_Stand", dx + 2.95, ROOM_D - 0.22, 0.1, 0.08, 0.12, "UI", room, z0=top_z)
    floor_box("Monitor_Base", dx + 2.85, ROOM_D - 0.3, 0.3, 0.18, 0.015, "UI", room, z0=top_z)
    floor_box("Monitor", dx + 2.68, ROOM_D - 0.2, 0.64, 0.03, 0.38, "UI", room, z0=top_z + 0.1)
    floor_box("Monitor_Screen", dx + 2.7, ROOM_D - 0.205, 0.6, 0.005, 0.34, "Screen", room, z0=top_z + 0.12)
    floor_box("Monitor_LED", dx + 2.72, ROOM_D - 0.17, 0.56, 0.01, 0.01, "Neon", room, z0=top_z + 0.3)
    floor_box("Keyboard", dx + 2.78, ROOM_D - 0.56, 0.44, 0.14, 0.02, "Furniture", room, z0=top_z)
    lx, ly = dx + 3.55, ROOM_D - 0.28
    cylinder("DeskLamp_Base", 0.07, 0.02, (lx, ly, top_z + 0.01), "Trim", room)
    cylinder("DeskLamp_Stem", 0.01, 0.38, (lx, ly, top_z + 0.2), "Trim", room, vertices=8)
    cone("DeskLamp_Shade", 0.12, 0.05, 0.14, (lx, ly, top_z + 0.43), "Trim", room)
    sphere("DeskLamp_Bulb", 0.035, (lx, ly, top_z + 0.38), "Glow", room)

    return room


def export(path, selection):
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=selection,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        object_types={"MESH"},
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
    )


def build_kit():
    """every object as its own model with the pivot at the origin, for unity prefabs.

    cards and panels face -y with the pivot in the middle. furniture, shelf and book
    have the pivot at the bottom middle. the string is 1 m on z, from the pivot up,
    so it can be stretched with just the scale.
    """
    kit = collection("Kit")
    models = {}

    def model(name, parts):
        obj = join(name, parts)
        # after join the origin is the first piece, the model pivot has to be at (0, 0, 0)
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.context.scene.cursor.location = (0, 0, 0)
        bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
        obj.select_set(False)
        models[name] = obj

    model("Card_Text", [box("a", (0.15, 0.005, 0.21), (0, 0, 0), "Card", kit)])
    model("Card_Ghost", [box("a", (0.15, 0.005, 0.21), (0, 0, 0), "Ghost", kit)])
    model("Card_Image", [box("a", (0.30, 0.01, 0.225), (0, 0, 0), "Trim", kit),
                         box("b", (0.27, 0.01, 0.195), (0, -0.002, 0), "Card", kit)])
    model("FileCard", [box("a", (0.06, 0.003, 0.04), (0, 0, 0), "Card", kit)])
    shelf = [box("a", (1.0, 0.35, 1.2), (0, 0, 0.6), "Wood", kit)]
    for i in range(3):
        shelf.append(box("d", (0.9, 0.02, 0.15), (0, -0.18, 1.02 - 0.17 * i), "Furniture", kit))
        shelf.append(box("h", (0.12, 0.02, 0.02), (0, -0.195, 1.02 - 0.17 * i), "Trim", kit))
    model("FileShelf", shelf)
    model("Book", [box("a", (0.17, 0.24, 0.04), (0, 0, 0.02), "Cover", kit),
                   box("b", (0.16, 0.23, 0.03), (0.006, 0, 0.02), "Card", kit)])
    dropdown = [box("a", (0.25, 0.01, 0.22), (0, 0.006, 0), "UI", kit)]
    for i in range(5):
        dropdown.append(box("r", (0.23, 0.004, 0.036), (0, -0.002, 0.088 - 0.042 * i),
                            "Accent" if i == 0 else "Card", kit))
    model("Dropdown", dropdown)
    model("TagBubble", [sphere("a", 0.025, (0, 0, 0), "Card", kit)])
    model("PlusButton", [sphere("a", 0.02, (0, 0, 0), "Accent", kit),
                         box("h", (0.022, 0.006, 0.005), (0, -0.018, 0), "Card", kit),
                         box("v", (0.005, 0.006, 0.022), (0, -0.018, 0), "Card", kit)])
    bpy.ops.mesh.primitive_cylinder_add(radius=0.002, depth=1.0, vertices=8, location=(0, 0, 0.5))
    model("Wire", [finish(bpy.context.object, "a", "Accent", kit)])
    legs = ((-1, -1), (1, -1), (-1, 1), (1, 1))
    model("Desk", [box("top", (1.6, 0.7, 0.04), (0, 0, 0.73), "Wood", kit),
                   box("drawer", (0.45, 0.6, 0.18), (0.55, 0, 0.62), "Furniture", kit)]
          + [box("l", (0.05, 0.05, 0.71), (0.76 * sx, 0.31 * sy, 0.355), "Furniture", kit) for sx, sy in legs])
    model("Chair", [box("seat", (0.46, 0.46, 0.06), (0, 0, 0.45), "Fabric", kit),
                    box("back", (0.46, 0.05, 0.5), (0, 0.205, 0.73), "Fabric", kit)]
          + [box("l", (0.04, 0.04, 0.42), (0.2 * sx, 0.2 * sy, 0.21), "Furniture", kit) for sx, sy in legs])
    # bed: long on y, headboard at +y
    model("Bed", [box("frame", (1.44, 2.04, 0.3), (0, 0, 0.15), "Wood", kit),
                  box("mattress", (1.4, 2.0, 0.18), (0, 0, 0.39), "Furniture", kit),
                  box("blanket", (1.46, 1.3, 0.05), (0, -0.35, 0.5), "Fabric", kit),
                  box("head", (1.44, 0.06, 0.95), (0, 1.03, 0.475), "Wood", kit),
                  box("p", (0.55, 0.35, 0.12), (-0.33, 0.75, 0.54), "Card", kit),
                  box("p", (0.55, 0.35, 0.12), (0.33, 0.75, 0.54), "Card", kit)])
    # wardrobe: doors face -y
    model("Wardrobe", [box("body", (1.2, 0.6, 2.2), (0, 0, 1.1), "Furniture", kit),
                       box("gap", (0.01, 0.005, 2.0), (0, -0.3, 1.1), "Trim", kit),
                       box("h", (0.02, 0.03, 0.2), (-0.06, -0.31, 1.1), "Trim", kit),
                       box("h", (0.02, 0.03, 0.2), (0.06, -0.31, 1.1), "Trim", kit)])

    out = os.path.join(os.path.dirname(FBX), "Models")
    os.makedirs(out, exist_ok=True)
    x = ROOM_W + 7.0
    for name, obj in models.items():
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        export(os.path.join(out, f"{name}.fbx"), selection=True)
        # in the .blend the models sit in a row next to the room so they dont overlap
        obj.location.x = x + obj.dimensions.x / 2
        x += obj.dimensions.x + 0.3
    bpy.ops.object.select_all(action="DESELECT")
    print("kit ok:", len(models), "models")
    return models


def assemble(models):
    """furnished room with copies of the kit models (linked duplicates).

    positions go into layout.json, unity uses it to put the Models/ prefabs in the Room scene.
    shell alone -> RoomShell.fbx, shell + copies -> Graybox.fbx (everything in one model).
    """
    placed = collection("Placed")
    items = []
    east, half_turn = -math.pi / 2, math.pi  # kit cards face -y, on the east wall they need to face -x

    def put(model, name, loc, rot=(0.0, 0.0, 0.0), scale=(1.0, 1.0, 1.0)):
        obj = models[model].copy()
        obj.name = name
        obj.location = loc
        obj.rotation_euler = rot
        obj.scale = scale
        placed.objects.link(obj)
        items.append((name, model, obj))

    def put_wire(name, a, b):
        dx, dy, dz = (b[i] - a[i] for i in range(3))
        length = math.sqrt(dx * dx + dy * dy + dz * dz)
        put("Wire", name, a, (0.0, math.acos(dz / length), math.atan2(dy, dx)), (1.0, 1.0, length))

    # furniture: just the desk and chair under the window and the file shelf next to it (drawers face south),
    # the rest stays empty, no cards on the walls
    put("Desk", "Desk", (DESK_X, ROOM_D - 0.36, 0))
    put("Chair", "Chair", (DESK_X, ROOM_D - 1.0, 0), (0, 0, half_turn))
    shelf_x = DESK_X + 2.4
    put("FileShelf", "FileShelf", (shelf_x, ROOM_D - 0.175, 0))
    for i in range(4):  # cards lying on the shelf
        put("FileCard", f"FileCard_{i + 1}", (shelf_x - 0.3 + 0.11 * i, ROOM_D - 0.2 - 0.04 * (i % 2), 1.2015),
            (math.pi / 2, 0, 0))

    # the book on the desk, one card floating next to the rug
    put("Book", "Book", (DESK_X - 0.55, ROOM_D - 0.38, 0.75))
    put("Card_Text", "TextCard_Floating", (RUG[0] + 1.3, RUG[1] + 0.9, 1.4))  # off to the side, not in front of the window

    bpy.context.view_layer.update()
    shell = bpy.data.collections["Room"]
    bpy.ops.object.select_all(action="DESELECT")
    for obj in shell.objects:
        obj.select_set(True)
    export(os.path.join(os.path.dirname(FBX), "RoomShell.fbx"), selection=True)
    for obj in placed.objects:
        obj.select_set(True)
    export(FBX, selection=True)
    bpy.ops.object.select_all(action="DESELECT")

    # for unity: position and local y, z axes of every copy, in blender coordinates
    layout = {"items": []}
    for name, model, obj in items:
        m = obj.matrix_world
        layout["items"].append({
            "name": name,
            "model": model,
            "position": list(m.translation),
            "axisY": list(m.col[1].xyz.normalized()),
            "axisZ": list(m.col[2].xyz.normalized()),
            "scale": list(obj.scale),
        })
    with open(os.path.join(os.path.dirname(FBX), "layout.json"), "w") as f:
        json.dump(layout, f, indent=1)
    print("room ok:", len(items), "instances,", len(shell.objects), "shell objects")


build_shell()
models = build_kit()
assemble(models)
bpy.ops.wm.save_as_mainfile(filepath=BLEND)  # room + the kit in a row
bpy.context.scene.collection.children.unlink(bpy.data.collections["Kit"])
bpy.ops.wm.save_as_mainfile(filepath=ROOM_BLEND)  # just the furnished room
