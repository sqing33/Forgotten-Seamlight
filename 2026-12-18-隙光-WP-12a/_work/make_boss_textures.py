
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

make('game/Assets/Authored/Resources/Bosses/MuZhong_Pigment.png', [(88, 70, 40), (150, 120, 58), (206, 170, 92), (60, 50, 32)], 12)
make('game/Assets/Authored/Resources/Bosses/LiuBai_Pigment.png', [(232, 228, 214), (178, 174, 160), (248, 246, 236), (60, 60, 62)], 34)
