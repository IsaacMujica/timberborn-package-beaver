"""Makes the practice body for modders: a simple beaver-like figure of our own with a skeleton, a picture and three animations.
Nothing of the game's beaver is in it. Usage: python practice_body.py <out folder>     (needs `pip install bpy`)
Writes PracticeBody.blend and PracticeBody.glb. Blender space: x to its left, -y is forward, z up; one unit is one tile."""
import math
import os
import sys

import bpy
from mathutils import Euler, Vector

SIDES = (('.L', 1), ('.R', -1))
# name: parent, start, end, thickness at both ends. Sides are written for the left.
BONES = {
    'hips': (None, (0, .10, .13), (0, .06, .26), .115, .120),
    'chest': ('hips', (0, .06, .26), (0, -.02, .40), .115, .075),
    'head': ('chest', (0, -.02, .40), (0, -.17, .455), .078, .048),
    'arm.L': ('chest', (.085, -.01, .355), (.15, -.02, .30), .036, .028),
    'forearm.L': ('arm.L', (.15, -.02, .30), (.185, -.07, .25), .028, .022),
    'hand.L': ('forearm.L', (.185, -.07, .25), (.20, -.11, .22), .026, .018),
    'thigh.L': ('hips', (.075, .07, .15), (.11, .02, .10), .060, .042),
    'shin.L': ('thigh.L', (.11, .02, .10), (.11, .08, .04), .038, .024),
    'foot.L': ('shin.L', (.11, .08, .04), (.12, -.05, .022), .028, .024),
    'tail': ('hips', (0, .17, .10), (0, .31, .055), .046, .032),
    'tail.end': ('tail', (0, .31, .055), (0, .50, .03), .034, .030),
}
# Flat parts: how far the balls are pulled along x, y and z.
FLAT = {'tail.end': (1.9, 1, .42)}
EARS = True
FUR, DARK, PALE = (.42, .26, .15, 1), (.16, .11, .09, 1), (.66, .48, .32, 1)


def both(name):
    """A limb on the left stands for the one on the right too."""
    parent, a, b, r, s = BONES[name]
    if not name.endswith('.L'): return [(name, parent, Vector(a), Vector(b), r, s)]
    turn = lambda text, side: text.replace('.L', side) if text else text
    return [(turn(name, side), turn(parent, side), Vector((a[0] * x, a[1], a[2])), Vector((b[0] * x, b[1], b[2])), r, s) for side, x in SIDES]


def add_to_head(side):
    """Where an ear sits: on the back of the head, however long and thick that is."""
    _, a, b, r, _ = BONES['head']
    middle = Vector(a).lerp(Vector(b), .1)
    return middle + r / .078 * Vector((side * .055, 0, .0695))


def make_skin():
    """Balls along every bone, melted together into one closed skin, then thinned to the size of the game's beavers."""
    balls = bpy.data.metaballs.new('balls')
    balls.resolution = .012
    balls.threshold = .1
    for name in BONES:
        for _, _, a, b, r, s in both(name):
            n = max(3, int((b - a).length / .012))
            for i in range(n + 1):
                e = balls.elements.new()
                e.co, e.radius = a.lerp(b, i / n), (r + (s - r) * i / n) * 1.12
                if name in FLAT:
                    e.type = 'ELLIPSOID'
                    e.size_x, e.size_y, e.size_z = FLAT[name]
    for side in (1, -1) if EARS else ():
        ear = balls.elements.new()
        ear.co, ear.radius = add_to_head(side), .024
    holder = bpy.data.objects.new('balls', balls)
    bpy.context.collection.objects.link(holder)
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(holder.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(holder)
    skin = bpy.data.objects.new('PracticeBody', mesh)
    bpy.context.collection.objects.link(skin)
    bpy.context.view_layer.objects.active = skin
    skin.select_set(True)
    for v in mesh.vertices: v.co.z = max(v.co.z, 0)          # flat soles
    thin = skin.modifiers.new('thin', 'DECIMATE')
    thin.ratio = min(1, 1300 / sum(len(p.vertices) - 2 for p in mesh.polygons))
    thin.use_symmetry, thin.symmetry_axis = True, 'X'
    bpy.ops.object.modifier_apply(modifier='thin')
    mesh.validate()
    return skin


def make_picture(skin, out):
    """Three plain colours side by side; a modder paints over it or puts another picture in."""
    size = 96
    image = bpy.data.images.new('PracticeBody', size, size)
    image.pixels = [c for y in range(size) for x in range(size) for c in (FUR, DARK, PALE)[min(2, x * 3 // size)]]
    image.pack()
    places = skin.data.uv_layers.new(name='UVMap')
    for face in skin.data.polygons:
        c = face.center
        ear, sole = c.z > .478 and abs(c.x) > .035, c.z < .035 and abs(c.x) > .06
        pale = face.normal.y < -.35 and abs(c.x) < .07 and .12 < c.z < .37
        patch = 1 if c.y > .27 or ear or sole or (c.y < -.2 and c.z > .4) else 2 if pale else 0
        for i in face.loop_indices:
            v = skin.data.vertices[skin.data.loops[i].vertex_index].co
            places.data[i].uv = ((patch + .5) / 3 + max(-.1, min(.1, v.x * .5)), .2 + v.z)
    material = bpy.data.materials.new('PracticeBody')
    material.use_nodes = True
    shader = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Roughness'].default_value = .9
    node = material.node_tree.nodes.new('ShaderNodeTexImage')
    node.image = image
    material.node_tree.links.new(node.outputs['Color'], shader.inputs['Base Color'])
    skin.data.materials.append(material)


def away(point, a, b):
    t = max(0, min(1, (point - a).dot(b - a) / (b - a).length_squared))
    return (point - a.lerp(b, t)).length


def make_skeleton(skin):
    data = bpy.data.armatures.new('Skeleton')
    skeleton = bpy.data.objects.new('Skeleton', data)
    bpy.context.collection.objects.link(skeleton)
    bpy.context.view_layer.objects.active = skeleton
    bpy.ops.object.mode_set(mode='EDIT')
    for name in BONES:
        for one, parent, a, b, _, _ in both(name):
            bone = data.edit_bones.new(one)
            bone.head, bone.tail, bone.roll = a, b, 0
            if parent: bone.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='DESELECT')
    skin.select_set(True)
    skeleton.select_set(True)
    bpy.context.view_layer.objects.active = skeleton
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    # Blender leaves out corners that it can't see from any bone, such as those inside a thick belly. They follow the nearest bone.
    for v in skin.data.vertices:
        if v.groups: continue
        near = min(data.bones, key=lambda bone: away(v.co, bone.head_local, bone.tail_local))
        skin.vertex_groups[near.name].add([v.index], 1, 'REPLACE')
    # A .glb holds four bones for each corner. Limited here, so Blender shows what the game will show.
    bpy.context.view_layer.objects.active = skin
    bpy.ops.object.vertex_group_limit_total(limit=4)
    bpy.ops.object.vertex_group_normalize_all(lock_active=False)
    return skeleton


def animate(skeleton, name, frames, pose, move=None):
    """pose(t) gives turns in degrees around the body's own axes (x: nod, y: roll, z: look round) for t from 0 to 1."""
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    skeleton.animation_data_create().action = action
    for frame in range(0, frames + 1, 2):
        t = frame / frames
        turns = pose(t)
        for bone in skeleton.pose.bones:
            bone.rotation_mode = 'QUATERNION'
            rest = bone.bone.matrix_local.to_3x3()
            turn = Euler([math.radians(a) for a in turns.get(bone.name, (0, 0, 0))]).to_matrix()
            bone.rotation_quaternion = (rest.inverted() @ turn @ rest).to_quaternion()
            bone.keyframe_insert('rotation_quaternion', frame=frame + 1)
        hips = skeleton.pose.bones['hips']
        hips.location = hips.bone.matrix_local.to_3x3().inverted() @ Vector((0, 0, move(t) if move else 0))
        hips.keyframe_insert('location', frame=frame + 1)


def wave(t, share=0): return math.sin(2 * math.pi * (t + share))


def walk(t):
    s = wave(t)
    return {'thigh.L': (26 * s, 0, 0), 'thigh.R': (-26 * s, 0, 0), 'shin.L': (22 * max(0, wave(t, .25)), 0, 0), 'shin.R': (22 * max(0, -wave(t, .25)), 0, 0),
            'foot.L': (-20 * s, 0, 0), 'foot.R': (20 * s, 0, 0), 'arm.L': (-22 * s, 0, 0), 'arm.R': (22 * s, 0, 0), 'tail': (0, 0, 9 * s), 'tail.end': (0, 0, 9 * wave(t, -.1)), 'chest': (4, 0, 4 * s), 'head': (-4, 0, -4 * s)}


def idle(t):
    s = wave(t)
    return {'chest': (1.6 * s, 0, 0), 'head': (-2 * s, 0, 7 * wave(t, .2)), 'arm.L': (2 * s, 0, 0), 'arm.R': (2 * s, 0, 0), 'tail.end': (4 * max(0, s), 0, 0)}


def greet(t):
    up = min(1, 4 * t, 4 * (1 - t))
    return {'arm.L': (0, -105 * up, 0), 'forearm.L': (0, -22 * up + 24 * up * wave(3 * t), 0), 'head': (0, 6 * up, 0)}


def main(out, name='PracticeBody'):
    os.makedirs(out, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 24
    skin = make_skin()
    make_picture(skin, out)
    skeleton = make_skeleton(skin)
    animate(skeleton, 'walk', 24, walk, lambda t: .006 * abs(wave(t)))
    animate(skeleton, 'wave', 48, greet)
    animate(skeleton, 'idle', 72, idle)
    bpy.context.scene.frame_end = 73
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, name + '.blend'), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(out, name + '.glb'), export_format='GLB', export_animation_mode='ACTIONS')
    print(len(skin.data.vertices), 'corners', sum(len(p.vertices) - 2 for p in skin.data.polygons), 'triangles', round(max(v.co.z for v in skin.data.vertices), 3), 'high')


if __name__ == '__main__':
    main(os.path.abspath(sys.argv[1]))
