import bpy, sys, bmesh
from mathutils import Vector
argv = sys.argv[sys.argv.index("--") + 1:]
src, dst = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
obj = [o for o in bpy.data.objects if o.type == 'MESH'][0]
bpy.context.view_layer.objects.active = obj
obj.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
axles = {"WheelRear": Vector((0.0, -0.403, 0.145)), "WheelFront": Vector((0.0, 0.298, 0.144))}
R = 0.165
def split(name, centre):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode='EDIT')
    bm = bmesh.from_edit_mesh(obj.data)
    n = 0
    for f in bm.faces:
        c = f.calc_center_median()
        d = ((c.y - centre.y) ** 2 + (c.z - centre.z) ** 2) ** 0.5
        f.select = d <= R and abs(c.x) <= 0.07
        n += f.select
    bmesh.update_edit_mesh(obj.data)
    bpy.ops.mesh.separate(type='SELECTED')
    bpy.ops.object.mode_set(mode='OBJECT')
    new = [o for o in bpy.context.selected_objects if o != obj][0]
    new.name = name
    # pivot on the axle so the wheel spins around its own centre
    bpy.context.scene.cursor.location = centre
    bpy.ops.object.select_all(action='DESELECT')
    new.select_set(True)
    bpy.context.view_layer.objects.active = new
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    print("SPLIT", name, "faces", n, "verts", len(new.data.vertices))
for k, v in axles.items(): split(k, v)
obj.name = "Body"
for o in bpy.data.objects:
    if o.type == 'MESH':
        o.data.name = o.name
        print("OBJ", o.name, "verts", len(o.data.vertices), "origin", tuple(round(c, 3) for c in o.location), "dims", tuple(round(c, 3) for c in o.dimensions))
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=dst, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', bake_space_transform=True, path_mode='COPY', embed_textures=False)
print("EXPORTED", dst)
