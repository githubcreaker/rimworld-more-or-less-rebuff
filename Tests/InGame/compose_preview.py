# /// script
# requires-python = ">=3.14"
# dependencies = ["pillow"]
# ///
"""Compose the Workshop preview, About/Preview.png: the title and the settings window over generated stars.

    uv run Tests/InGame/compose_preview.py RESULTS/core/settings-window.png TITLE_FONT.ttf "More or Less Rebuff/About/Preview.png"

The screenshot is the one the in-game tests' main scenario saves. The stars and the shaded title are those of Old
Wounds' preview, from its compose_starfield_preview.py. One --seed always gives the same stars.
"""

import argparse
import math
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

WIDTH, HEIGHT = 1280, 720
MARGIN = 44
# The settings window in the screenshot, how large it is drawn, and its border's color.
WINDOW_SIZE = (900, 700)
SCALE = 0.75
BORDER = (97, 108, 122)

NIGHT = (0, 1, 19)
# Chosen from a few thousand: its bright stars keep clear of the title.
SEED = 2790
STARS = 815
STAR_COLOR = (255, 255, 255)
# A star's radius and the strength of its center, from the faintest to the brightest. Most are near the faintest.
RADIUS = (0.85, 1.6)
STRENGTH = (0.4, 1.5)
FAINTNESS = 3

# Each line fades from the first color at its top to the second at its foot, as the titles on RimWorld's own previews
# do: "RimWorld" from near white to gray, and an expansion's name to about three quarters of its color.
GRAY = ((250, 250, 250), (165, 165, 168))
AMBER = ((246, 188, 80), (189, 145, 62))
# Each line's text, font size, colors and the space above it. In lowercase: the font draws every letter as a capital,
# and its own capital O is a badge.
TITLE = (("more or", 54, AMBER, 0), ("less", 107, GRAY, 30), ("rebuff", 107, GRAY, 14))
# The title's edge and the glow behind it, each darker than the background.
EDGE_COLOR = (0, 0, 6)
GLOW_COLOR = (0, 0, 8)


def mix(first, second, share):
    """The color this share of the way from the first to the second."""
    return tuple(round(a + (b - a) * share) for a, b in zip(first, second, strict=True))


def stars(seed):
    """Each star's place, radius and strength.

    Only random() is used: of the generator's methods, it is the one Python promises to keep the same for a seed.
    """
    draw = random.Random(seed).random
    for _ in range(STARS):
        x, y = draw() * WIDTH, draw() * HEIGHT
        size = draw() ** FAINTNESS
        yield (
            x,
            y,
            RADIUS[0] + (RADIUS[1] - RADIUS[0]) * size,
            STRENGTH[0] + (STRENGTH[1] - STRENGTH[0]) * size,
        )


def add_stars(image, seed):
    """Light each star on the image: solid at the center if it is bright, and soft at the edge."""
    pixels = image.load()
    assert pixels is not None
    for x, y, radius, strength in stars(seed):
        reach = math.ceil(radius * 3)
        for py in range(max(0, int(y) - reach), min(HEIGHT, int(y) + reach + 1)):
            for px in range(max(0, int(x) - reach), min(WIDTH, int(x) + reach + 1)):
                distance = math.hypot(px + 0.5 - x, py + 0.5 - y)
                light = min(1.0, strength * math.exp(-((distance / radius) ** 2)))
                pixels[px, py] = mix(pixels[px, py], STAR_COLOR, light)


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


def add_window(image, shot):
    """The settings window on the right, with a shadow. Returns its left edge."""
    window = lift_window(shot)
    x = WIDTH - MARGIN - window.width
    y = (HEIGHT - window.height) // 2
    shadow = Image.new("L", image.size, 0)
    shadow.paste(180, (x + 6, y + 10, x + 6 + window.width, y + 10 + window.height))
    image.paste((4, 4, 4), mask=shadow.filter(ImageFilter.GaussianBlur(14)))
    image.paste(window, (x, y))
    return x


def add_title(image, font_path, right):
    """The title on the left, ending before right, each line shaded from top to foot."""
    fonts = [ImageFont.truetype(font_path, size) for _, size, _, _ in TITLE]
    boxes = [font.getbbox(line[0]) for font, line in zip(fonts, TITLE, strict=True)]
    heights = [box[3] - box[1] for box in boxes]
    top = (HEIGHT - sum(heights) - sum(line[3] for line in TITLE)) // 2
    letters = Image.new("L", image.size, 0)
    edges = Image.new("L", image.size, 0)
    colors = Image.new("RGB", image.size)
    for (text, _, shades, space), font, box, height in zip(
        TITLE, fonts, boxes, heights, strict=True
    ):
        top += space
        if MARGIN + box[2] - box[0] > right:
            sys.exit(
                "The title runs into the window: make its font sizes or SCALE smaller."
            )
        place = (MARGIN - box[0], top - box[1])
        ImageDraw.Draw(letters).text(place, text, font=font, fill=255)
        ImageDraw.Draw(edges).text(place, text, font=font, fill=255, stroke_width=4)
        for row in range(height):
            color = mix(*shades, row / (height - 1))
            ImageDraw.Draw(colors).line((0, top + row, WIDTH, top + row), fill=color)
        top += height
    halo = letters.filter(ImageFilter.MaxFilter(11)).filter(ImageFilter.GaussianBlur(8))
    image.paste(GLOW_COLOR, mask=halo.point([round(a * 0.85) for a in range(256)]))
    image.paste(EDGE_COLOR, mask=edges)
    image.paste(colors, mask=letters)


def main():
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("shot")
    parser.add_argument("font")
    parser.add_argument("out")
    parser.add_argument("--seed", type=int, default=SEED)
    options = parser.parse_args()

    image = Image.new("RGB", (WIDTH, HEIGHT), NIGHT)
    add_stars(image, options.seed)
    left = add_window(image, Image.open(options.shot).convert("RGB"))
    add_title(image, options.font, left - MARGIN)
    image.save(options.out, optimize=True)


if __name__ == "__main__":
    main()
