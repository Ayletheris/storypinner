# pictures for the deck: video frames cropped, code "screenshots", own simple memes, loop sketch
import math
from PIL import Image, ImageDraw, ImageFont

OUT = "C:/Users/alucu/AppData/Local/Temp/claude/aface04b153377c1/d9af1d83-d4a7-494e-b71c-bd180fad334f/scratchpad/deck/pics/"
YT = OUT + "../yt/"
F = "C:/Windows/Fonts/"
mono = lambda s: ImageFont.truetype(F + "consola.ttf", s)
ui = lambda s: ImageFont.truetype(F + "segoeui.ttf", s)
uib = lambda s: ImageFont.truetype(F + "segoeuib.ttf", s)
hand = lambda s: ImageFont.truetype(F + "segoepr.ttf", s)
import os
os.makedirs(OUT, exist_ok=True)

# 1. video frames without the unity bar and the black bands
for i in (1, 2, 3):
    im = Image.open(YT + f"maxres{i}.jpg").convert("RGB")
    im.crop((0, 62, 1280, 688)).save(OUT + f"frame{i}.png")
frames = [Image.open(OUT + f"frame{i}.png") for i in (1, 2, 3)]

# 2. code screenshot (dark editor), from PinchRay.cs
src = open("E:/CC/storypinner/Unity/Assets/Graybox/Cards/PinchRay.cs", encoding="utf-8").read().splitlines()
start = next(i for i, l in enumerate(src) if "pinch only counts if the fingers stay together" in l) - 12
code = src[start:start + 18]
W, H = 1400, 900
im = Image.new("RGB", (W, H), "#1E1E1E")
d = ImageDraw.Draw(im)
d.rectangle((0, 0, W, 44), fill="#2D2D30")
d.text((18, 10), "PinchRay.cs", font=ui(20), fill="#CCCCCC")
f = mono(28)
for n, line in enumerate(code):
    y = 66 + n * 44
    d.text((14, y), str(start + n + 1).rjust(3), font=f, fill="#6E7681")
    s = line.replace("\t", "    ")[:70]
    col = "#6A9955" if s.strip().startswith("//") else "#D4D4D4"
    d.text((80, y), s, font=f, fill=col)
im.save(OUT + "code.png")

# 3. unity samples (the parts taken from unity), as a project window list
rows = [
    ("Assets", 0, "#D4D4D4"), ("Samples", 1, "#D4D4D4"),
    ("XR Hands / 1.10.0", 2, "#9CDCFE"), ("HandVisualizer   (hand meshes)", 3, "#D4D4D4"),
    ("XR Interaction Toolkit / 3.6.1", 2, "#9CDCFE"), ("Hands Interaction Demo   (xr rig with hands)", 3, "#D4D4D4"),
    ("Starter Assets", 3, "#D4D4D4"), ("XR Device Simulator   (editor only)", 3, "#D4D4D4"),
    ("XR / XRI   (settings from the labs)", 1, "#D4D4D4"),
    ("Graybox   (mine)", 1, "#7FE3FF"), ("Cards  Intro  Rendering  Editor  Models", 2, "#7FE3FF"),
]
im = Image.new("RGB", (W, H), "#252526")
d = ImageDraw.Draw(im)
d.rectangle((0, 0, W, 44), fill="#2D2D30")
d.text((18, 10), "Project", font=ui(20), fill="#CCCCCC")
for n, (t, lvl, col) in enumerate(rows):
    y = 80 + n * 70
    x = 40 + lvl * 60
    d.rectangle((x, y + 6, x + 30, y + 30), fill="#C8A04A" if col != "#7FE3FF" else "#3D7FA8")
    d.text((x + 46, y), t, font=ui(30), fill=col)
im.save(OUT + "samples.png")

# 4. meme: saved pins vs used pins (own, plain)
im = Image.new("RGB", (1200, 1200), "white")
d = ImageDraw.Draw(im)
for k, (title, num, sub) in enumerate([("pins i saved", "400", "for my story"), ("pins i looked at again", "0", "")]):
    y0 = k * 600
    d.rectangle((0, y0, 1200, y0 + 598), fill="#F4F1EA" if k == 0 else "#10162B")
    fg = "#10162B" if k == 0 else "#F4F1EA"
    d.text((60, y0 + 60), title, font=uib(64), fill=fg)
    d.text((60, y0 + 160), num, font=uib(260), fill="#E61433" if k == 1 else fg)
    if sub: d.text((640, y0 + 330), sub, font=ui(48), fill=fg)
im.save(OUT + "meme_pins.png")

# 5. meme/diagram: a screen vs the room (top view)
im = Image.new("RGB", (1400, 900), "#F4F1EA")
d = ImageDraw.Draw(im)
d.text((70, 40), "on a screen", font=uib(54), fill="#10162B")
d.text((780, 40), "in the room", font=uib(54), fill="#10162B")
d.rounded_rectangle((120, 150, 520, 820), 30, outline="#10162B", width=8)
for r in range(4):
    for c in range(3):
        d.rectangle((160 + c * 115, 200 + r * 150, 250 + c * 115, 320 + r * 150), fill="#BFC5D2")
d.text((150, 830), "scroll... forever", font=hand(30), fill="#4A4A55")
cx, cy, R = 1020, 500, 270
for i in range(16):
    a = 2 * math.pi * i / 16
    x, y = cx + R * math.cos(a), cy + R * math.sin(a)
    d.rectangle((x - 28, y - 20, x + 28, y + 20), fill="#7FE3FF" if i % 3 else "#3D5A99")
d.ellipse((cx - 30, cy - 30, cx + 30, cy + 30), fill="#10162B")
d.text((cx - 70, cy + 50), "you", font=hand(34), fill="#4A4A55")
d.text((810, 830), "all of them, around you", font=hand(30), fill="#4A4A55")
im.save(OUT + "screen_vs_room.png")

# 6. meme: over link vs the first apk
im = Image.new("RGB", (1400, 760), "#10162B")
d = ImageDraw.Draw(im)
im.paste(frames[0].resize((660, 323)), (20, 160))
d.rectangle((720, 160, 1380, 483), fill="black")
d.text((870, 300), "Nod to load in", font=ui(44), fill="white")
d.text((20, 40), "over link", font=uib(56), fill="#7FE3FF")
d.text((720, 40), "the first apk", font=uib(56), fill="#E61433")
d.text((20, 540), "same project. same scene.", font=ui(40), fill="#D6E6F5")
d.text((20, 610), "(the quest had no head device for the rig)", font=ui(32), fill="#8FA0C0")
im.save(OUT + "meme_apk.png")

# 7. sketch of the loop, paper style like the storyboard
im = Image.new("RGB", (1200, 1200), "#F4F1EA")
d = ImageDraw.Draw(im)
steps = [("nod", "load in"), ("clap", "cards come out"), ("point + pinch", "grab a card"),
         ("let go", "it floats there"), ("flick", "throw it away"), ("fist", "bring it back")]
cx, cy, R = 600, 620, 400
pts = []
for i, (t, s) in enumerate(steps):
    a = -math.pi / 2 + 2 * math.pi * i / len(steps)
    pts.append((cx + R * math.cos(a), cy + R * math.sin(a)))
for i in range(len(steps)):
    (x1, y1), (x2, y2) = pts[i], pts[(i + 1) % len(steps)]
    if i == len(steps) - 1:
        (x2, y2) = pts[4]  # fist goes back to the card from the flick, then the loop goes on from clap
        continue
    d.line((x1 + (x2 - x1) * 0.28, y1 + (y2 - y1) * 0.28, x1 + (x2 - x1) * 0.72, y1 + (y2 - y1) * 0.72), fill="#C47A1F", width=5)
    ex, ey = x1 + (x2 - x1) * 0.72, y1 + (y2 - y1) * 0.72
    ang = math.atan2(y2 - y1, x2 - x1)
    d.polygon([(ex, ey), (ex - 24 * math.cos(ang - 0.45), ey - 24 * math.sin(ang - 0.45)), (ex - 24 * math.cos(ang + 0.45), ey - 24 * math.sin(ang + 0.45))], fill="#C47A1F")
# fist -> back to let go (dashed feel: short pieces)
(x1, y1), (x2, y2) = pts[5], pts[3]
for k in range(8):
    t0, t1 = 0.22 + k * 0.07, 0.22 + k * 0.07 + 0.04
    d.line((x1 + (x2 - x1) * t0, y1 + (y2 - y1) * t0, x1 + (x2 - x1) * t1, y1 + (y2 - y1) * t1), fill="#3D5A99", width=5)
for (t, s), (x, y) in zip(steps, pts):
    d.rectangle((x - 150, y - 70, x + 150, y + 70), fill="white", outline="#10162B", width=4)
    tw = d.textlength(t, font=hand(40))
    d.text((x - tw / 2, y - 58), t, font=hand(40), fill="#10162B")
    sw = d.textlength(s, font=hand(28))
    d.text((x - sw / 2, y + 8), s, font=hand(28), fill="#4A4A55")
d.text((60, 40), "the loop", font=hand(54), fill="#10162B")
im.save(OUT + "loop.png")
print("ok")
