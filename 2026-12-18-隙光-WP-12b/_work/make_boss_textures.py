
from PIL import Image, ImageDraw
import random

def make(path, palette, seed):
    rnd = random.Random(seed)
    img = Image.new('RGBA', (1024, 1024), palette[0] + (255,))
    d = ImageDraw.Draw(img)
    for i in range(0, 1024, 64):
        d.rectangle([i, 0, i + 32, 1024], fill=palette[1] + (255,))
    for i in range(0, 1024, 128):
        d.ellipse([i, i, i + 96, i + 96], fill=palette[2] + (255,))
    for _ in range(80):
        x = rnd.randrange(0, 1000); y = rnd.randrange(0, 1000); r = rnd.randrange(4, 30)
        c = palette[rnd.randrange(len(palette))]
        d.ellipse([x, y, x + r, y + r], fill=c + (255,))
    img.save(path)
    print('wrote', path, img.size)

B = 'game/Assets/Authored/Resources/Bosses/'
make(B + 'ZheCheng_Pigment.png', [(232, 216, 186), (186, 60, 44), (248, 240, 220), (80, 40, 30)], 51)
make(B + 'JianYing_Pigment.png', [(48, 48, 58), (120, 120, 132), (230, 230, 236), (20, 20, 24)], 52)
make(B + 'DieQiao_Pigment.png', [(188, 150, 100), (120, 85, 50), (240, 220, 180), (60, 40, 30)], 53)
make(B + 'ZhiYuan_Pigment.png', [(80, 140, 170), (220, 200, 120), (240, 240, 240), (30, 60, 80)], 54)
make(B + 'DuanGe_Pigment.png', [(20, 80, 60), (80, 240, 180), (240, 80, 200), (0, 20, 20)], 55)
make(B + 'QueZhen_Pigment.png', [(30, 30, 60), (120, 90, 200), (230, 200, 120), (10, 10, 20)], 56)
