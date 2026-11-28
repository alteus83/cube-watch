"""Disegna l'icona di CubeWatch (un chip) e la salva come src/CubeWatch.App/cubewatch.ico.
Uso: python3 tools/make_icon.py"""
from PIL import Image, ImageDraw

S = 1024            # disegno grande, poi ridotto per avere bordi lisci
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

PIN_L, PIN_D = (205, 212, 216), (176, 188, 194)   # piedini: metà chiara, metà scura
G_L, G_D = (124, 183, 115), (93, 158, 82)          # verde della placchetta
DIE, DIE_D, DIE_IN = (69, 85, 96), (56, 69, 78), (88, 108, 120)

# Piedini: 5 per lato
lung, larg, passo, inizio = 105, 78, 165, 168
for i in range(5):
    p = inizio + i * passo
    # sopra e sotto (metà sinistra chiara, destra scura)
    for y in (62, S - 62 - lung):
        d.rounded_rectangle((p, y, p + larg, y + lung), radius=38, fill=PIN_L)
        d.rectangle((p + larg // 2, y + 20, p + larg, y + lung - 20), fill=PIN_D)
        d.rounded_rectangle((p + larg // 2, y, p + larg, y + lung), radius=38, fill=PIN_D)
        d.rectangle((p, y + 38, p + larg // 2, y + lung - 38), fill=PIN_L)
    # sinistra e destra (metà alta chiara, bassa scura)
    for x in (62, S - 62 - lung):
        d.rounded_rectangle((x, p, x + lung, p + larg), radius=38, fill=PIN_L)
        d.rounded_rectangle((x, p + larg // 2, x + lung, p + larg), radius=38, fill=PIN_D)
        d.rectangle((x + 38, p, x + lung - 38, p + larg // 2), fill=PIN_L)

# Placchetta verde con effetto "metà chiara / metà scura" in diagonale
corpo = (150, 150, S - 150, S - 150)
d.rounded_rectangle(corpo, radius=50, fill=G_L)
scura = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ds = ImageDraw.Draw(scura)
ds.polygon([(S, 150), (S, S), (150, S)], fill=G_D)
maschera = Image.new("L", (S, S), 0)
ImageDraw.Draw(maschera).rounded_rectangle(corpo, radius=50, fill=255)
img.paste(scura, (0, 0), Image.composite(scura.split()[3], Image.new("L", (S, S), 0), maschera))

# Parte centrale scura (il "die") con la tacca in basso
die = (310, 310, S - 310, S - 310)
d.rounded_rectangle(die, radius=36, fill=DIE)
d.polygon([(S - 310, 310 + 36), (S - 310, S - 310 - 36), (310 + 36, S - 310)], fill=DIE_D)
d.rounded_rectangle(die, radius=36, outline=None)
d.rounded_rectangle((385, 385, S - 385, S - 385), radius=60, fill=DIE_IN)

img.resize((256, 256), Image.LANCZOS)
sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)]
img.save("src/CubeWatch.App/cubewatch.ico", sizes=sizes)

print("Icona creata")
