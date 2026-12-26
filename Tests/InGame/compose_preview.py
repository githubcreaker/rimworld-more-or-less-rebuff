# /// script
# requires-python = ">=3.14"
# dependencies = ["pillow"]
# ///
"""Compose the plain Workshop preview, which compose_starfield_preview.py builds on, from the screenshot of the settings window that the in-game tests' main scenario saves.

The title goes on the left, in the given font. The settings window goes on the right, lifted off the screenshot, over
that screenshot blurred and darkened.

    uv run Tests/InGame/compose_preview.py RESULTS/core/settings-window.png TITLE_FONT.ttf OUT.png
"""

import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

WIDTH, HEIGHT = 1280, 720
MARGIN = 44
# The screenshot's size, the settings window's in it, how large the window is drawn, and its border's color.
SHOT_SIZE = (1280, 800)
WINDOW_SIZE = (900, 700)
SCALE = 0.75
BORDER = (97, 108, 122)

WHITE = (240, 240, 236)
AMBER = (232, 176, 72)
EDGE_COLOR = (14, 16, 19)
# Each line's text, font size, color and the space above it. In lowercase: the font draws every letter as a capital,
# and its own capital O is a badge.
TITLE = (
    ("more or", 54, AMBER, 0),
    ("less", 107, WHITE, 30),
    ("rebuff", 107, WHITE, 14),
)


def open_shot(path):
    shot = Image.open(path).convert("RGB")
    if shot.size != SHOT_SIZE:
        sys.exit(
            f"The screenshot is {shot.size[0]} x {shot.size[1]}, not {SHOT_SIZE[0]} x {SHOT_SIZE[1]}."
        )
    return shot


def background(shot):
    """The screenshot, blurred and darkened, and darker still toward the right."""
    top = (shot.height - HEIGHT) // 2
    image = shot.crop((0, top, WIDTH, top + HEIGHT)).filter(
        ImageFilter.GaussianBlur(40)
    )
    image = Image.blend(image, Image.new("RGB", image.size, (12, 14, 17)), 0.62)
    shade = Image.linear_gradient("L").rotate(90, expand=True).resize(image.size)
    image.paste((8, 9, 11), mask=shade.point([int(a * 0.55) for a in range(256)]))
    return image


def lift_window(shot):
    """The settings window, found by its border's color, at the size it is drawn."""
    channels = [
        channel.point([255 * (value == wanted) for value in range(256)])
        for channel, wanted in zip(shot.split(), BORDER, strict=True)
    ]
    box = ImageChops.darker(ImageChops.darker(*channels[:2]), channels[2]).getbbox()
    if box is None or (box[2] - box[0], box[3] - box[1]) != WINDOW_SIZE:
        sys.exit(
            f"The settings window isn't {WINDOW_SIZE[0]} x {WINDOW_SIZE[1]}: check the screenshot."
        )
    size = (round(WINDOW_SIZE[0] * SCALE), round(WINDOW_SIZE[1] * SCALE))
    window = shot.crop(box).resize(size, Image.Resampling.LANCZOS)
    # Its border is one pixel wide, which the smaller size dims.
    ImageDraw.Draw(window).rectangle((0, 0, size[0] - 1, size[1] - 1), outline=BORDER)
    return window


def add_window(image, shot, shift=(8, 12), blur=18, strength=200, color=(0, 0, 0)):
    """The settings window on the right, with a shadow. Returns its left edge."""
    window = lift_window(shot)
    x = WIDTH - MARGIN - window.width
    y = (HEIGHT - window.height) // 2
    left, top = x + shift[0], y + shift[1]
    shadow = Image.new("L", image.size, 0)
    shadow.paste(strength, (left, top, left + window.width, top + window.height))
    image.paste(color, mask=shadow.filter(ImageFilter.GaussianBlur(blur)))
    image.paste(window, (x, y))
    return x


def title_lines(font_path, right):
    """Each line of the title, on the left and ending before right: its text, font, color, place, top and height."""
    fonts = [ImageFont.truetype(font_path, size) for _, size, _, _ in TITLE]
    boxes = [font.getbbox(line[0]) for font, line in zip(fonts, TITLE, strict=True)]
    if MARGIN + max(box[2] - box[0] for box in boxes) > right:
        sys.exit(
            "The title runs into the window: make its font sizes or SCALE smaller."
        )
    height = sum(box[3] - box[1] for box in boxes) + sum(line[3] for line in TITLE)
    top = (HEIGHT - height) // 2
    for (text, _, color, space), font, box in zip(TITLE, fonts, boxes, strict=True):
        top += space
        yield text, font, color, (MARGIN - box[0], top - box[1]), top, box[3] - box[1]
        top += box[3] - box[1]


def main(shot_path, font_path, out_path):
    shot = open_shot(shot_path)
    image = background(shot)
    left = add_window(image, shot)
    draw = ImageDraw.Draw(image)
    for text, font, color, place, _, _ in title_lines(font_path, left - MARGIN):
        draw.text(
            place, text, font=font, fill=color, stroke_width=6, stroke_fill=EDGE_COLOR
        )
    image.save(out_path, optimize=True)


if __name__ == "__main__":
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    main(*sys.argv[1:])
