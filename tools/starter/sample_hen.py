"""A hen of our own with five animations of its own: an animal that doesn't stand like a beaver, so nothing of the game's beaver is copied onto it.
Usage: python sample_hen.py <out folder>     (needs `pip install bpy`)"""
import math
import os
import sys

import bpy

import practice_body as body
from practice_body import wave

BONES = {
    'hips': (None, (0, .09, .19), (0, .01, .19), .085, .100),
    'chest': ('hips', (0, .01, .19), (0, -.07, .215), .100, .078),
    'neck': ('chest', (0, -.09, .245), (0, -.125, .33), .052, .036),
    'head': ('neck', (0, -.125, .33), (0, -.145, .375), .038, .036),
    'beak': ('head', (0, -.17, .368), (0, -.21, .358), .015, .008),
    'comb': ('head', (0, -.165, .415), (0, -.105, .430), .020, .018),
    'thigh.L': ('hips', (.05, .02, .14), (.055, .01, .085), .042, .024),
    'shin.L': ('thigh.L', (.055, .01, .085), (.055, .025, .03), .013, .012),
    'foot.L': ('shin.L', (.055, .02, .014), (.058, -.045, .010), .017, .015),
    'tail': ('hips', (0, .13, .235), (0, .20, .33), .050, .034),
    'wing.L': ('chest', (.080, -.03, .225), (.098, .11, .205), .042, .026),
}
FLAT = {'comb': (.45, 1, 1.5), 'tail': (.45, 1, 1.2), 'wing.L': (.4, 1, 1.3), 'foot.L': (1.5, 1, .6)}
WHITE, RED, YELLOW, GREY = (.86, .82, .74, 1), (.70, .12, .09, 1), (.85, .55, .12, 1), (.60, .55, .48, 1)
PATCH = {'comb': 1, 'beak': 2, 'shin': 2, 'foot': 2, 'tail': 3, 'wing': 3}


def paint(skin):
    """Each part has one of four plain colours."""
    size = 64
    image = bpy.data.images.new('Hen', size, size)
    image.pixels = [c for y in range(size) for x in range(size) for c in (WHITE, RED, YELLOW, GREY)[x * 4 // size]]
    image.pack()
    places = skin.data.uv_layers.new(name='UVMap')
    limbs = [(name.split('.')[0], a, b, r) for one in BONES for name, _, a, b, r, _ in body.both(one)]
    for face in skin.data.polygons:
        part = min(limbs, key=lambda limb: body.away(face.center, limb[1], limb[2]) - limb[3])[0]
        for i in face.loop_indices: places.data[i].uv = ((PATCH.get(part, 0) + .5) / 4, .5)
    material = bpy.data.materials.new('Hen')
    material.use_nodes = True
    shader = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Roughness'].default_value = .9
    node = material.node_tree.nodes.new('ShaderNodeTexImage')
    node.image = image
    material.node_tree.links.new(node.outputs['Color'], shader.inputs['Base Color'])
    skin.data.materials.append(material)


def stand(t):
    look = max(-1, min(1, 3 * wave(t)))
    return {'head': (0, 0, 28 * look), 'neck': (3 * wave(2 * t), 0, 0), 'tail': (3 * wave(2 * t), 0, 0)}


def walk(t):
    s, nod = wave(t), 12 * wave(2 * t)
    return {'thigh.L': (32 * s, 0, 0), 'thigh.R': (-32 * s, 0, 0), 'shin.L': (34 * max(0, wave(t, .25)), 0, 0), 'shin.R': (34 * max(0, -wave(t, .25)), 0, 0),
            'foot.L': (-32 * s - 34 * max(0, wave(t, .25)), 0, 0), 'foot.R': (32 * s - 34 * max(0, -wave(t, .25)), 0, 0), 'neck': (nod, 0, 0), 'head': (-nod, 0, 0), 'tail': (0, 0, 8 * s)}


FOLDED = {f'{part}.{side}': turn for side in 'LR' for part, turn in (('thigh', (55, 0, 0)), ('shin', (-95, 0, 0)), ('foot', (40, 0, 0)))}


def sleep(t): return {**FOLDED, 'neck': (-38, 0, 0), 'head': (62 + 2 * wave(t), 0, 0), 'chest': (1.5 * wave(t), 0, 0)}


def eat(t):
    down = max(0, min(1, 4 * t, 4 * (.75 - t)))
    peck = down * max(0, wave(4 * t))
    return {'hips': (26 * down, 0, 0), 'thigh.L': (-26 * down, 0, 0), 'thigh.R': (-26 * down, 0, 0), 'neck': (58 * down + 14 * peck, 0, 0), 'head': (8 * down, 0, 0)}


def swim(t):
    s = wave(2 * t)
    return {'thigh.L': (30 * s, 0, 0), 'thigh.R': (-30 * s, 0, 0), 'neck': (5 * wave(t), 0, 0), 'tail': (0, 0, 10 * wave(t))}


def main(out):
    os.makedirs(out, exist_ok=True)
    body.BONES, body.FLAT, body.EARS = BONES, FLAT, False
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 24
    skin = body.make_skin()
    skin.name = 'Hen'
    paint(skin)
    skeleton = body.make_skeleton(skin)
    body.animate(skeleton, 'walk', 20, walk, lambda t: .006 * abs(wave(t)))
    body.animate(skeleton, 'eat', 96, eat)
    body.animate(skeleton, 'sleep', 72, sleep, lambda t: -.095)
    body.animate(skeleton, 'swim', 48, swim, lambda t: -.05 + .008 * wave(t))
    body.animate(skeleton, 'stand', 96, stand)
    bpy.context.scene.frame_end = 97
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, 'Hen.blend'), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(out, 'Hen.glb'), export_format='GLB', export_animation_mode='ACTIONS')
    print(len(skin.data.vertices), 'corners', round(max(v.co.z for v in skin.data.vertices), 3), 'high')


if __name__ == '__main__':
    main(os.path.abspath(sys.argv[1]))
