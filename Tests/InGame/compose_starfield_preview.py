# /// script
# requires-python = ">=3.14"
# dependencies = ["pillow"]
# ///
"""Compose the Workshop preview, About/Preview.png: compose_preview.py's, with generated stars behind it and a shaded title.

    uv run Tests/InGame/compose_starfield_preview.py RESULTS/core/settings-window.png TITLE_FONT.ttf "More or Less Rebuff/About/Preview.png"

The stars and the shading are those of Old Wounds' preview. One --seed always gives the same stars.
"""

import argparse
import math
import random

import compose_preview as plain
from PIL import Image, ImageDraw, ImageFilter

WIDTH, HEIGHT = plain.WIDTH, plain.HEIGHT
# Chosen from a few thousand: its bright stars keep clear of the title.
SEED = 2790
STARS = 815
NIGHT = (0, 1, 19)
STAR_COLOR = (255, 255, 255)
# A star's radius and the strength of its center, from the faintest to the brightest. Most are near the faintest.
RADIUS = (0.85, 1.6)
STRENGTH = (0.4, 1.5)
FAINTNESS = 3
# Each line of the title fades from the first color at its top to the second at its foot, as the titles on RimWorld's
# own previews do: "RimWorld" from near white to gray, and an expansion's name to about three quarters of its color.
SHADES = {
    plain.WHITE: ((250, 250, 250), (165, 165, 168)),
    plain.AMBER: ((246, 188, 80), (189, 145, 62)),
}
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


def add_title(image, font_path, right):
    """The title on the left, ending before right, each line shaded from top to foot."""
    letters = Image.new("L", image.size, 0)
    edges = Image.new("L", image.size, 0)
    colors = Image.new("RGB", image.size)
    for text, font, color, place, top, height in plain.title_lines(font_path, right):
        ImageDraw.Draw(letters).text(place, text, font=font, fill=255)
        ImageDraw.Draw(edges).text(place, text, font=font, fill=255, stroke_width=4)
        for row in range(height):
            shade = mix(*SHADES[color], row / (height - 1))
            ImageDraw.Draw(colors).line((0, top + row, WIDTH, top + row), fill=shade)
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

    shot = plain.open_shot(options.shot)
    image = Image.new("RGB", (WIDTH, HEIGHT), NIGHT)
    add_stars(image, options.seed)
    left = plain.add_window(image, shot, (6, 10), 14, 180, (4, 4, 4))
    add_title(image, options.font, left - plain.MARGIN)
    image.save(options.out, optimize=True)


if __name__ == "__main__":
    main()
