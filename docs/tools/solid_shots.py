# plain viewport-style pictures of the graybox: workbench, solid gray, studio light, outlines
# run: blender -b room.blend -P solid_shots.py -- <out dir>
import sys, math, bpy
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sh = sc.display.shading
sh.light = "STUDIO"
sh.color_type = "SINGLE"
sh.single_color = (0.8, 0.8, 0.8)
sh.show_cavity = True
sh.cavity_type = "BOTH"
sh.show_object_outline = True
sh.show_shadows = False
sh.background_type = "VIEWPORT"
sh.background_color = (0.24, 0.24, 0.24)
sc.render.resolution_x, sc.render.resolution_y = 1600, 1000
sc.render.film_transparent = False
sc.render.image_settings.file_format = "PNG"
# hide lights / glow helpers so its just shapes
for o in sc.objects:
    if o.type in {"LIGHT", "CAMERA"}:
        o.hide_render = True

cam_data = bpy.data.cameras.new("Shot")
cam = bpy.data.objects.new("Shot", cam_data)
sc.collection.objects.link(cam)
sc.camera = cam

def shot(name, loc, target, lens=24, ortho=None, hide=()):
    for o in sc.objects:
        if any(o.name.startswith(h) for h in hide):
            o.hide_render = True
    cam.location = loc
    d = Vector(target) - Vector(loc)
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    if ortho:
        cam_data.type, cam_data.ortho_scale = "ORTHO", ortho
    else:
        cam_data.type, cam_data.lens = "PERSP", lens
    cam_data.clip_end = 500
    sc.render.filepath = f"{out}/{name}.png"
    bpy.ops.render.render(write_still=True)
    for o in sc.objects:
        if any(o.name.startswith(h) for h in hide):
            o.hide_render = False

W, D = 40.0, 80.0
rug = (W / 2, D - 4.0)
# whole room from above, ceiling and the south wall off
shot("solid_top", (W / 2, D / 2 - 30, 70), (W / 2, D / 2 + 8, 0), lens=28, hide=("Ceiling", "Wall_South"))
# the corner you start in: rug, desk under the window, shelf (ceiling off so the light gets in)
shot("solid_start", (rug[0] - 5, rug[1] - 9, 6.5), (rug[0] + 0.5, D - 0.5, 1.5), lens=26, hide=("Ceiling",))
# close: desk, chair, shelf, book
shot("solid_desk", (W / 2 + 1.5, D - 5.5, 2.6), (W / 2 + 0.8, D - 0.5, 0.8), lens=30, hide=("Ceiling",))
print("done")
