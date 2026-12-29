"""Draws the two pictures of the guide from our own models. Usage: python guide_pictures.py <folder with .glb files> <out folder>     (needs `pip install bpy`)"""
import os
import sys

import bpy
from mathutils import Vector

FOLDER, OUT = map(os.path.abspath, sys.argv[1:3])


def scene(wide, high, across, middle, way):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    s.render.engine, s.cycles.samples, s.render.resolution_x, s.render.resolution_y = 'CYCLES', 48, wide, high
    s.render.image_settings.file_format, s.render.image_settings.quality = 'JPEG', 88
    s.view_settings.view_transform = 'Standard'
    s.world = bpy.data.worlds.new('sky')
    s.world.color = (.75, .8, .8)
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    sun.data.energy, sun.rotation_euler = 2, (.7, .3, .5)
    camera = bpy.data.objects.new('camera', bpy.data.cameras.new('camera'))
    camera.data.type, camera.data.ortho_scale = 'ORTHO', across
    way = Vector(way).normalized()
    camera.location, camera.rotation_euler = Vector(middle) + way * 6, (-way).to_track_quat('-Z', 'Y').to_euler()
    for one in (sun, camera): s.collection.objects.link(one)
    s.camera = camera
    bpy.ops.mesh.primitive_plane_add(size=20)
    bpy.context.object.data.materials.append(plain('ground', (.22, .3, .27, 1)))
    return s


def plain(name, color, light=0):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    shader = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = color
    shader.inputs['Emission Color'].default_value, shader.inputs['Emission Strength'].default_value = color, light
    return material


def load(name, x=0):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(FOLDER, name + '.glb'))
    new = [one for one in bpy.data.objects if one not in before]
    for one in new:
        if one.parent is None: one.location.x += x
        if one.type == 'ARMATURE': one.animation_data_clear()
        if one.name.startswith('Icosphere'): one.hide_render = True
    skeleton = next((one for one in new if one.type == 'ARMATURE'), None)
    if skeleton:
        for bone in skeleton.pose.bones: bone.matrix_basis.identity()
    return new, skeleton


def save(s, name):
    s.render.filepath = os.path.join(OUT, name)
    bpy.ops.render.render(write_still=True)


s = scene(1200, 420, 4.3, (0, 0, .3), (.35, -1, .28))
for i, name in enumerate(('Otter', 'Raccoon', 'Mole', 'Hare', 'Dragon', 'Hen')): load(name, (i - 2.5) * .66)
save(s, 'samples.jpg')

s = scene(900, 520, 1.45, (0, .05, .25), (.75, -1, .3))
new, skeleton = load('PracticeBody', -.36)
load('PracticeBody', .36)
mark, line = plain('mark', (.95, .7, .2, 1), 1), plain('line', (1, 1, 1, 1), .8)
for one in new:
    if one.type == 'MESH' and not one.hide_render:
        for slot in one.material_slots:
            shader = next(n for n in slot.material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
            shader.inputs['Alpha'].default_value = .3
for bone in skeleton.data.bones:
    a, b = skeleton.matrix_world @ bone.head_local, skeleton.matrix_world @ bone.tail_local
    bpy.ops.mesh.primitive_uv_sphere_add(radius=.014, location=a)
    bpy.context.object.data.materials.append(mark)
    if bone.children: b = skeleton.matrix_world @ next((one for one in bone.children if one.name in ('chest', 'head')), bone.children[0]).head_local
    bpy.ops.mesh.primitive_cylinder_add(radius=.004, depth=(b - a).length, location=(a + b) / 2, rotation=(b - a).to_track_quat('Z', 'Y').to_euler())
    bpy.context.object.data.materials.append(line)
save(s, 'joints.jpg')
