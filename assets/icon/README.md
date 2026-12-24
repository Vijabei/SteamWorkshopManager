# Workshop Manager icon

The knight's helmet with the glowing visor, made by Vijabei.

**All rights reserved. The icon is not covered by the Apache License of the code** (decided 2026-12-24). Forks and other works based on Workshop Manager need an icon of their own. See [NOTICE](../../NOTICE).

- `workshop-manager-icon.png` - the original, 805 × 805 pixels with a transparent background.
- `../../Resources/app.ico` - made from it, with the sizes 16, 20, 24, 32, 40, 48, 64, 128 and 256 pixels. It is the icon of `WorkshopManager.exe` and of every window of the app.

To rebuild the `.ico` after changing the picture (Python with Pillow):

    from PIL import Image
    Image.open("assets/icon/workshop-manager-icon.png").convert("RGBA").save(
        "Resources/app.ico", format="ICO",
        sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)])
