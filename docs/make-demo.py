# Redraws the README animation. Needs Pillow: pip install pillow, then python docs/make-demo.py
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

W, H, S = 800, 500, 2
# Twice the size shown in the README, so the corners look smooth.
OUT = (1440, 900)
SCREEN = (40, 76, 760, 476)
BAR = 446
FPS = 20
FONTS = Path("C:/Windows/Fonts")


def font(size, bold=False):
    return ImageFont.truetype(str(FONTS / ("seguisb.ttf" if bold else "segoeui.ttf")), size * S)


CAPTION, SMALL, SMALL_BOLD, KEY = font(22, True), font(12), font(12, True), font(17, True)


def ease(t):
    t = max(0.0, min(1.0, t))
    return 1 - (1 - t) ** 3


def mix(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def box(d, r, fill, radius=0, outline=None, width=1):
    d.rounded_rectangle([round(v * S) for v in r], round(radius * S), fill, outline, width * S)


def buttons(d, right, y, colour):
    x = right - 66
    d.line([x * S, (y + 5) * S, (x + 9) * S, (y + 5) * S], colour, 3)
    d.rectangle([(x + 22) * S, y * S, (x + 31) * S, (y + 9) * S], None, colour, 3)
    d.line([(x + 44) * S, y * S, (x + 53) * S, (y + 9) * S], colour, 3)
    d.line([(x + 53) * S, y * S, (x + 44) * S, (y + 9) * S], colour, 3)


def window(img, r, draw):
    """Draws a window at r, clipped to its own rounded frame."""
    layer = Image.new("RGB", img.size, "#ffffff")
    draw(ImageDraw.Draw(layer), r)
    mask = Image.new("L", img.size, 0)
    box(ImageDraw.Draw(mask), r, 255, 6)
    img.paste(layer, (0, 0), mask)
    box(ImageDraw.Draw(img), r, None, 6, "#c9cbe0")


def report(d, r):
    x0, y0, x1, _ = r
    box(d, (x0, y0, x1, y0 + 32), "#f1f3f8")
    d.text(((x0 + 14) * S, (y0 + 16) * S), "Report", "#3b4150", SMALL, "lm")
    buttons(d, x1, y0 + 11, "#6b7280")
    w = min(400, x1 - x0 - 56)
    x, y = (x0 + x1 - w) / 2, y0 + 60
    box(d, (x, y, x + w * .42, y + 16), "#2b2f3a", 8)
    for i, part in enumerate((1, .93, .97, .65)):
        box(d, (x, y + 36 + i * 21, x + w * part, y + 45 + i * 21), "#cfd5e1", 4)
    box(d, (x, y + 128, x + w * .48, y + 196), "#e4e0fb", 9)
    box(d, (x + w * .52, y + 128, x + w, y + 196), "#d8f0ec", 9)
    for i, part in enumerate((.96, .82, .9)):
        box(d, (x, y + 216 + i * 21, x + w * part, y + 225 + i * 21), "#cfd5e1", 4)


def chat(d, r):
    x0, y0, x1, y1 = r
    box(d, r, "#fbfaff")
    box(d, (x0, y0, x1, y0 + 32), "#6655df")
    d.text(((x0 + 14) * S, (y0 + 16) * S), "Chat", "#ffffff", SMALL_BOLD, "lm")
    y = y0 + 48
    for mine, w, lines in ((0, .6, 2), (1, .56, 1), (0, .5, 1), (1, .6, 2)):
        w, h = (x1 - x0) * w, 18 + lines * 14
        x = x1 - 12 - w if mine else x0 + 40
        if not mine:
            box(d, (x0 + 12, y, x0 + 32, y + 20), "#2f9e8f", 10)
        box(d, (x, y, x + w, y + h), "#6655df" if mine else "#e9e6fa", 10)
        for i in range(lines):
            box(d, (x + 11, y + 12 + i * 14, x + w - 14 - i * 26, y + 19 + i * 14), "#cdc6ff" if mine else "#a9a0df", 3)
        y += h + 14
    box(d, (x0 + 12, y1 - 38, x1 - 12, y1 - 12), "#ffffff", 13, "#d6d1f3")


def background():
    # A plain colour here leaves more of the 256 colours for the wallpaper.
    img = Image.new("RGB", (W * S, H * S), "#4a39b4")
    wall = Image.new("RGB", img.size)
    wd = ImageDraw.Draw(wall)
    for x in range(W * S):
        wd.line([x, 0, x, H * S], tuple(round(v) for v in mix((159, 216, 255), (143, 123, 240), x / (W * S))))
    mask = Image.new("L", img.size, 0)
    box(ImageDraw.Draw(mask), SCREEN, 255, 12)
    img.paste(wall, (0, 0), mask)
    return img, mask


BACK, MASK = background()


def frame(report_at, chat_at, caption, keys=0.0, cursor=None, click=False, chat_on_top=False):
    screen = BACK.copy()
    order = [(report_at, report), (chat_at, chat)]
    for r, draw in order if chat_on_top else order[::-1]:
        window(screen, r, draw)
    d = ImageDraw.Draw(screen)
    box(d, (SCREEN[0], BAR, SCREEN[2], SCREEN[3]), "#eef1f8")
    for i, c in enumerate(("#6655df", "#2f9e8f", "#f0a13a", "#8b93a7")):
        box(d, (354 + i * 25, BAR + 7, 370 + i * 25, BAR + 23), c, 4)
    img = BACK.copy()
    img.paste(screen, (0, 0), MASK)
    d = ImageDraw.Draw(img)
    d.text((W / 2 * S, 40 * S), caption, "#ffffff", CAPTION, "mm")
    if keys:
        y = 372 + (1 - keys) * 12
        box(d, (290, y, 510, y + 56), "#241a5e", 12)
        for x, w, text in ((302, 60, "Ctrl"), (370, 54, "Alt"), (432, 66, "D")):
            box(d, (x, y + 10, x + w, y + 46), "#ffffff", 7)
            d.text(((x + w / 2) * S, (y + 28) * S), text, "#2b2f3a", KEY, "mm")
    if cursor:
        x, y = cursor
        if click:
            box(d, (x - 14, y - 14, x + 14, y + 14), None, 14, "#6655df", 3)
        shape = [(0, 0), (0, 19), (4.5, 15), (7.5, 22), (10.5, 20.7), (7.6, 14), (13.5, 14)]
        d.polygon([((x + a) * S, (y + b) * S) for a, b in shape], "#111111", "#ffffff", 3)
    return img.resize(OUT, Image.LANCZOS)


SMALL_REPORT, FULL, BESIDE = (64, 104, 440, 416), (40, 76, 760, BAR), (40, 76, 546, BAR)
FREE_CHAT, DOCKED_CHAT = (470, 122, 704, 424), (548, 76, 760, BAR)
frames, times = [], []


def hold(ms, *args, **kw):
    frames.append(frame(*args, **kw))
    times.append(ms)


def move(seconds, make):
    n = round(seconds * FPS)
    for i in range(1, n + 1):
        hold(1000 // FPS, **make(ease(i / n)))


def to_button(r, start, t):
    return mix(start, (r[2] - 40, r[1] + 16), t)


ONE, TWO, THREE = "Normally, maximizing covers your chat", "Dock your chat with one shortcut", "Now maximized windows stop beside it"
REST = (330, 330)
hold(700, SMALL_REPORT, FREE_CHAT, ONE, cursor=REST, chat_on_top=True)
move(.6, lambda t: dict(report_at=SMALL_REPORT, chat_at=FREE_CHAT, caption=ONE, cursor=to_button(SMALL_REPORT, REST, t), chat_on_top=True))
END = to_button(SMALL_REPORT, REST, 1)
hold(200, SMALL_REPORT, FREE_CHAT, ONE, cursor=END, click=True, chat_on_top=True)
move(.35, lambda t: dict(report_at=mix(SMALL_REPORT, FULL, t), chat_at=FREE_CHAT, caption=ONE, cursor=END))
hold(1500, FULL, FREE_CHAT, ONE, cursor=END)
move(.35, lambda t: dict(report_at=mix(FULL, SMALL_REPORT, t), chat_at=FREE_CHAT, caption=TWO, cursor=END, chat_on_top=True))
hold(400, SMALL_REPORT, FREE_CHAT, TWO, cursor=END, chat_on_top=True)
move(.2, lambda t: dict(report_at=SMALL_REPORT, chat_at=FREE_CHAT, caption=TWO, keys=t, cursor=END, chat_on_top=True))
hold(600, SMALL_REPORT, FREE_CHAT, TWO, keys=1, cursor=END, chat_on_top=True)
move(.4, lambda t: dict(report_at=SMALL_REPORT, chat_at=mix(FREE_CHAT, DOCKED_CHAT, t), caption=TWO, keys=1, cursor=END, chat_on_top=True))
hold(1100, SMALL_REPORT, DOCKED_CHAT, TWO, keys=1, cursor=END, chat_on_top=True)
hold(600, SMALL_REPORT, DOCKED_CHAT, THREE, cursor=END, chat_on_top=True)
hold(200, SMALL_REPORT, DOCKED_CHAT, THREE, cursor=END, click=True, chat_on_top=True)
move(.35, lambda t: dict(report_at=mix(SMALL_REPORT, BESIDE, t), chat_at=DOCKED_CHAT, caption=THREE, cursor=END, chat_on_top=True))
hold(2800, BESIDE, DOCKED_CHAT, THREE, cursor=END, chat_on_top=True)

# One shared palette keeps the colours steady and the file small.
picks = [frames[0], frames[-1], next(f for f, t in zip(frames, times) if t == 1100)]
w, h = OUT
sheet = Image.new("RGB", (w, h * len(picks) + 320))
for i, f in enumerate(picks):
    sheet.paste(f, (0, i * h))
# Small areas lose their colour unless they also appear in larger blocks.
for i, c in enumerate(("#f0a13a", "#2f9e8f", "#6655df", "#8b93a7")):
    sheet.paste(c, (i * 360, h * len(picks), i * 360 + 360, h * len(picks) + 320))
palette = sheet.quantize(255, Image.Quantize.MEDIANCUT, kmeans=2)
flat = [f.quantize(palette=palette, dither=Image.Dither.NONE) for f in frames]
# Colour 255 is unused by the palette, so it can mark the see-through corners.
corners = Image.new("L", (W * S, H * S), 255)
box(ImageDraw.Draw(corners), (0, 0, W - 1 / S, H - 1 / S), 0, 19)
corners = corners.resize(OUT, Image.LANCZOS).point(lambda v: 255 if v > 127 else 0)
for f in flat:
    f.paste(255, (0, 0), corners)
out = Path(__file__).with_name("demo.gif")
flat[0].save(out, save_all=True, append_images=flat[1:], duration=times, loop=0, optimize=False, transparency=255)
print(f"{len(frames)} frames, {sum(times) / 1000:.1f} s, {out.stat().st_size // 1024} KB")
