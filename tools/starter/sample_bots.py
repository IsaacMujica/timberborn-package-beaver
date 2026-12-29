"""Two bots of our own, put together from stiff parts as the game's bots are: a Porter from barrel staves for Folktails and a Dasher from riveted drums for Iron Teeth.
They have no animations: Package Beaver gives them those of the game's bot. Usage: python sample_bots.py <out folder>     (needs `pip install bpy`)"""
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

import practice_body as body

# As in practice_body.py, but where a bot bends. The last two numbers aren't used: every part has its own shape.
BONES = {
    'hips': (None, (0, 0, .19), (0, -.02, .29), 1, 1),
    'chest': ('hips', (0, -.02, .29), (0, -.12, .45), 1, 1),
    'head': ('chest', (0, -.12, .45), (0, -.29, .47), 1, 1),
    'arm.L': ('chest', (.13, -.07, .37), (.20, -.07, .315), 1, 1),
    'forearm.L': ('arm.L', (.20, -.07, .315), (.265, -.075, .245), 1, 1),
    'hand.L': ('forearm.L', (.265, -.075, .245), (.30, -.085, .195), 1, 1),
    'thigh.L': ('hips', (.12, -.04, .20), (.135, -.045, .115), 1, 1),
    'shin.L': ('thigh.L', (.135, -.045, .115), (.14, -.01, .05), 1, 1),
    'foot.L': ('shin.L', (.14, -.01, .05), (.14, -.15, .02), 1, 1),
    'tail': ('hips', (0, .13, .17), (0, .24, .12), 1, 1),
    'tail.end': ('tail', (0, .24, .12), (0, .44, .055), 1, 1),
}
OAK, PALE, IRON, DARK, GLOW, TEAL, STEEL, RUST = range(8)
COLORS = [(112, 74, 44), (186, 152, 108), (74, 74, 78), (38, 34, 34), (246, 214, 120), (52, 98, 102), (134, 140, 142), (150, 84, 48)]
WOOD = (OAK, PALE)


class Parts:
    """Collects closed little shapes, each held by one bone and coloured from one field of the picture."""

    def __init__(self):
        self.corners, self.faces, self.places, self.bones = [], [], [], []

    def add(self, bone, color, points, faces, along=None):
        start = len(self.corners)
        points = [Vector(p) for p in points]
        middle = sum(points, Vector()) / len(points)
        along = Vector(along or (0, 0, 1)).normalized()
        self.corners += points
        self.bones += [bone] * len(points)
        for face in faces:
            normal = (points[face[1]] - points[face[0]]).cross(points[face[2]] - points[face[0]])
            if normal.dot(sum((points[i] for i in face), Vector()) / len(face) - middle) < 0: face = face[::-1]
            across = normal.cross(along)
            across = across.normalized() if across.length > 1e-9 else Vector((1, 0, 0))
            down = across.cross(normal).normalized()
            self.faces.append([start + i for i in face])
            # The grain runs along the part. One field is as wide as a third of a tile.
            self.places.append([(color % 4 / 4 + .125 + max(-.115, min(.115, (points[i] - middle).dot(across) * .75)),
                                 color // 4 / 2 + .25 + max(-.235, min(.235, (points[i] - middle).dot(down) * .75))) for i in face])

    def pair(self, make, bone, *rest):
        for side, x in body.SIDES: make(bone.replace('.L', side), x, *rest)

    def tube(self, bone, color, stations, sides=8, start=0, squash=(1, 1)):
        """A round thing along a line: stations are (place, radius)."""
        places = [Vector(p) for p, _ in stations]
        way = (places[-1] - places[0]).normalized()
        one = way.orthogonal().normalized() if abs(way.x) > .9 or abs(way.x) < .01 and abs(way.y) < .01 else Vector((1, 0, 0))
        one = (one - way * one.dot(way)).normalized()
        two = way.cross(one)
        points = [p + r * (squash[0] * math.cos(a) * one + squash[1] * math.sin(a) * two) for p, (_, r) in zip(places, stations) for a in (start + math.tau * i / sides for i in range(sides))]
        faces = [(k * sides + i, k * sides + (i + 1) % sides, (k + 1) * sides + (i + 1) % sides, (k + 1) * sides + i) for k in range(len(places) - 1) for i in range(sides)]
        self.add(bone, color, points, faces + [tuple(range(sides)), tuple(range(len(points) - sides, len(points)))], way)

    def box(self, bone, color, middle, size, tilt=0, slim=1, along=(0, 0, 1)):
        """`slim` is how much smaller the top is, `tilt` turns it around x in degrees."""
        turn = Matrix.Rotation(math.radians(tilt), 3, 'X')
        x, y, z = (s / 2 for s in size)
        points = [Vector(middle) + turn @ Vector((a * x * (slim if c > 0 else 1), b * y * (slim if c > 0 else 1), c * z)) for a in (-1, 1) for b in (-1, 1) for c in (-1, 1)]
        self.add(bone, color, points, [(0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)], turn @ Vector(along))


def porter():
    """A walking barrel with a crate for a head."""
    p = Parts()
    axis = lambda t: Vector((0, .01 - .11 * t, .165 + .26 * t))
    swell = lambda t: .118 + .034 * math.sin(math.pi * t)
    p.tube('hips', DARK, [(axis(0), .112), (axis(.44), .138)], 10)
    p.tube('chest', DARK, [(axis(.45), .137), (axis(1), .112)], 10)
    for i in range(10):                                                     # staves with gaps between them, as stock planks have
        a = math.tau * (i + .5) / 10
        for bone, spans in (('hips', (0, .22, .43)), ('chest', (.45, .72, 1))):
            points = []
            for t in spans:
                for turn, r in ((-.27, 1), (.27, 1), (.27, .86), (-.27, .86)):
                    points.append(axis(t) + Vector((math.cos(a + turn), math.sin(a + turn) * .92, .39 * math.sin(a + turn))) * swell(t) * r)
            faces = [(k * 4 + j, k * 4 + (j + 1) % 4, k * 4 + 4 + (j + 1) % 4, k * 4 + 4 + j) for k in (0, 1) for j in range(4)] + [(0, 1, 2, 3), (8, 9, 10, 11)]
            p.add(bone, PALE if i % 3 == 1 else OAK, points, faces, (0, -.11, .26))
    p.tube('hips', IRON, [(axis(.16), .141), (axis(.23), .148)], 12)
    p.tube('chest', IRON, [(axis(.78), .147), (axis(.85), .140)], 12)
    p.tube('head', IRON, [((0, -.105, .425), .045), ((0, -.125, .465), .045)], 8)
    p.box('head', OAK, (0, -.185, .50), (.17, .19, .11), 6, .94, (0, 1, 0))
    p.box('head', PALE, (0, -.18, .565), (.19, .215, .022), 6, .96, (1, 0, 0))   # the lid
    p.box('head', PALE, (0, -.295, .478), (.115, .055, .062), 6, .92, (1, 0, 0))  # the snout
    p.box('head', DARK, (0, -.324, .505), (.05, .02, .026), 6)
    p.box('head', PALE, (0, -.317, .433), (.052, .012, .042), 6)                  # teeth
    for x in (-1, 1):
        p.tube('head', IRON, [((x * .046, -.272, .527), .027), ((x * .047, -.291, .529), .027)], 8)
        p.tube('head', GLOW, [((x * .047, -.290, .529), .019), ((x * .047, -.297, .530), .017)], 8)
        p.tube('head', OAK, [((x * .068, -.115, .57), .026), ((x * .072, -.115, .607), .020)], 6)
    def arm(bone, x):
        at = lambda a, y, z: (x * a, y, z)
        part = bone.split('.')[0]
        if part == 'arm': p.tube(bone, IRON, [(at(.105, -.07, .38), .036), (at(.150, -.07, .357), .036)], 8); p.tube(bone, OAK, [(at(.13, -.07, .37), .024), (at(.20, -.07, .315), .022)], 7)
        elif part == 'forearm': p.tube(bone, IRON, [(at(.20, -.094, .315), .027), (at(.20, -.046, .315), .027)], 8); p.tube(bone, OAK, [(at(.20, -.07, .315), .020), (at(.265, -.075, .245), .026)], 7)
        elif part == 'hand':
            p.box(bone, PALE, at(.272, -.078, .232), (.044, .062, .048), 0, .9)
            for y in (-.104, -.058): p.box(bone, OAK, at(.292, y, .192), (.026, .026, .054), 0, 1.15)
        elif part == 'thigh': p.tube(bone, IRON, [(at(.100, -.04, .20), .052), (at(.150, -.04, .20), .052)], 10); p.box(bone, OAK, at(.13, -.044, .155), (.034, .056, .095))
        elif part == 'shin': p.tube(bone, IRON, [(at(.112, -.045, .115), .029), (at(.158, -.045, .115), .029)], 8); p.box(bone, PALE, at(.137, -.028, .082), (.036, .050, .085), -20)
        elif part == 'foot': p.box(bone, OAK, at(.14, -.075, .022), (.082, .185, .044), 0, .85, (0, 1, 0)); p.box(bone, IRON, at(.14, -.150, .026), (.088, .030, .040), 0, .9)
    for bone in ('arm.L', 'forearm.L', 'hand.L', 'thigh.L', 'shin.L', 'foot.L'): p.pair(arm, bone)
    p.tube('tail', IRON, [((0, .10, .185), .040), ((0, .15, .165), .036)], 8)
    p.box('tail', OAK, (0, .19, .143), (.075, .12, .034), -24, 1, (0, 1, 0))
    for x, long in ((-.062, .19), (0, .23), (.062, .19)): p.box('tail.end', PALE if x else OAK, (x, .235 + long / 2, .122 - .165 * long), (.056, long, .026), -19, 1, (0, 1, 0))
    for y in (.27, .38): p.box('tail.end', IRON, (0, y, .125 - .34 * (y - .24)), (.196, .022, .034), -19)
    return p


def dasher():
    """Low, light and all metal: a boiler on thin legs, with a stove pipe."""
    p = Parts()
    p.tube('hips', TEAL, [((0, .115, .20), .070), ((0, .095, .205), .100), ((0, .0, .235), .104)], 10)
    p.tube('hips', STEEL, [((0, .012, .23), .112), ((0, -.012, .238), .112)], 10)
    p.tube('chest', TEAL, [((0, -.012, .245), .104), ((0, -.06, .32), .108), ((0, -.115, .405), .080), ((0, -.125, .42), .050)], 10)
    p.tube('chest', STEEL, [((0, -.060, .318), .115), ((0, -.074, .342), .113)], 10)
    p.tube('chest', DARK, [((0, -.135, .285), .046), ((0, -.166, .295), .046)], 8)
    p.tube('chest', GLOW, [((0, -.165, .295), .034), ((0, -.171, .297), .034)], 8)
    p.tube('chest', RUST, [((0, .035, .33), .026), ((0, .055, .47), .026)], 8)
    p.tube('chest', DARK, [((0, .055, .47), .036), ((0, .059, .50), .036)], 8)
    p.tube('head', STEEL, [((0, -.115, .425), .034), ((0, -.135, .465), .034)], 8)
    p.box('head', TEAL, (0, -.195, .485), (.155, .19, .085), 10, .86, (0, 1, 0))
    p.box('head', STEEL, (0, -.205, .533), (.12, .15, .018), 10, .8)
    p.box('head', STEEL, (0, -.31, .452), (.10, .06, .046), 10, .9)
    p.box('head', DARK, (0, -.338, .474), (.044, .02, .022), 10)
    p.box('head', PALE, (0, -.330, .418), (.044, .012, .034), 10)
    for x in (-1, 1):
        p.box('head', DARK, (x * .043, -.288, .497), (.052, .022, .042), 10)
        p.box('head', GLOW, (x * .043, -.299, .496), (.036, .008, .026), 10)
        p.tube('head', STEEL, [((x * .062, -.13, .505), .024), ((x * .080, -.12, .53), .019)], 6)
    def limb(bone, x):
        at = lambda a, y, z: (x * a, y, z)
        part = bone.split('.')[0]
        if part == 'arm': p.tube(bone, STEEL, [(at(.095, -.07, .375), .031), (at(.150, -.07, .360), .031)], 8); p.tube(bone, TEAL, [(at(.135, -.07, .366), .020), (at(.20, -.07, .315), .018)], 6)
        elif part == 'forearm': p.tube(bone, STEEL, [(at(.20, -.090, .315), .022), (at(.20, -.050, .315), .022)], 8); p.tube(bone, STEEL, [(at(.20, -.07, .315), .013), (at(.236, -.073, .276), .013)], 6); p.tube(bone, TEAL, [(at(.230, -.073, .283), .021), (at(.265, -.075, .245), .021)], 6)
        elif part == 'hand':
            p.tube(bone, RUST, [(at(.262, -.075, .250), .026), (at(.280, -.080, .222), .026)], 8)
            for y in (-.099, -.062): p.box(bone, STEEL, at(.293, y, .193), (.018, .020, .055), 0, 1.2)
        elif part == 'thigh': p.tube(bone, STEEL, [(at(.098, -.04, .20), .041), (at(.146, -.04, .20), .041)], 8); p.box(bone, TEAL, at(.134, -.043, .155), (.022, .042, .095))
        elif part == 'shin': p.tube(bone, RUST, [(at(.118, -.045, .115), .023), (at(.156, -.045, .115), .023)], 8); p.tube(bone, STEEL, [(at(.138, -.045, .115), .014), (at(.14, -.010, .045), .014)], 6)
        elif part == 'foot': p.box(bone, STEEL, at(.14, -.070, .016), (.062, .185, .032), 0, .8, (0, 1, 0)); p.tube(bone, RUST, [(at(.118, -.010, .046), .020), (at(.162, -.010, .046), .020)], 8)
    for bone in ('arm.L', 'forearm.L', 'hand.L', 'thigh.L', 'shin.L', 'foot.L'): p.pair(limb, bone)
    p.tube('tail', STEEL, [((0, .105, .19), .034), ((0, .15, .165), .030)], 8)
    p.box('tail', TEAL, (0, .195, .143), (.055, .11, .028), -24, 1, (0, 1, 0))
    p.box('tail.end', STEEL, (0, .34, .088), (.135, .215, .020), -18, 1, (0, 1, 0))
    p.box('tail.end', TEAL, (0, .34, .096), (.095, .165, .020), -18, 1, (0, 1, 0))
    return p


def picture(name):
    """Eight fields with grain, brush marks and pale worn edges, all drawn here."""
    size, luck = 256, random.Random(name)
    wide, high = size // 4, size // 2
    pixels = [0.] * (size * size * 4)
    for n, color in enumerate(COLORS):
        left, low = n % 4 * wide, n // 4 * high
        lines = [luck.gauss(0, 1) for _ in range(wide)]
        lines = [(lines[i - 1] + lines[i] + lines[(i + 1) % wide]) / 3 for i in range(wide)]
        bands = [luck.gauss(0, 1) for _ in range(17)]
        for y in range(high):
            band = bands[y // 8] * (8 - y % 8) / 8 + bands[y // 8 + 1] * (y % 8) / 8
            for x in range(wide):
                rough = .10 * lines[(x + int(1.5 * band)) % wide] + .03 * luck.gauss(0, 1) if n in WOOD else .05 * band + .035 * luck.gauss(0, 1)
                if n == GLOW: rough = 0
                k = ((low + y) * size + left + x) * 4
                pixels[k:k + 4] = [max(0., min(1., c / 255 * (1 + rough))) for c in color] + [1.]
    image = bpy.data.images.new(name, size, size)
    image.pixels = pixels
    image.pack()
    return image


def make(name, parts, out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(parts.corners, [], parts.faces)
    places = mesh.uv_layers.new(name='UVMap')
    for face, uvs in zip(mesh.polygons, parts.places):
        for i, uv in zip(face.loop_indices, uvs): places.data[i].uv = uv
    skin = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(skin)
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    shader = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Roughness'].default_value = .8
    node = material.node_tree.nodes.new('ShaderNodeTexImage')
    node.image = picture(name)
    material.node_tree.links.new(node.outputs['Color'], shader.inputs['Base Color'])
    mesh.materials.append(material)
    data = bpy.data.armatures.new('Skeleton')
    skeleton = bpy.data.objects.new('Skeleton', data)
    bpy.context.collection.objects.link(skeleton)
    bpy.context.view_layer.objects.active = skeleton
    bpy.ops.object.mode_set(mode='EDIT')
    body.BONES = BONES
    for one in BONES:
        for bone_name, parent, a, b, _, _ in body.both(one):
            bone = data.edit_bones.new(bone_name)
            bone.head, bone.tail = a, b
            if parent: bone.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    # Every part belongs whole to one bone, so nothing stretches.
    for bone in set(parts.bones): skin.vertex_groups.new(name=bone).add([i for i, one in enumerate(parts.bones) if one == bone], 1, 'REPLACE')
    skin.parent = skeleton
    skin.modifiers.new('Skeleton', 'ARMATURE').object = skeleton
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, name + '.blend'), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(out, name + '.glb'), export_format='GLB', export_animations=False)
    print(name, len(parts.corners), 'corners', len(parts.faces), 'faces', round(max(v.z for v in parts.corners), 3), 'high')


if __name__ == '__main__':
    target = os.path.abspath(sys.argv[1])
    os.makedirs(target, exist_ok=True)
    make('Porter', porter(), target)
    make('Dasher', dasher(), target)
