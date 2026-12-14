"""Assemble les images d'une vidéo Unity en MP4 (H.264) avec une légende et l'instant du mouvement.
python mp4.py <dossier_images> <sortie.mp4> <fps> <debut_s> "<légende>" [largeur=1280] [crf=20]
Les images (frame_*.jpg ou frame_*.png) peuvent être plus grandes que la vidéo (ex. 1920x1080 réduites en 1280x720 :
les bords sont plus nets). Nécessite Pillow et imageio-ffmpeg (pip install imageio-ffmpeg)."""
import glob, os, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor
import imageio_ffmpeg
from PIL import Image, ImageDraw, ImageFont

dossier, sortie, fps, debut, legende = sys.argv[1], sys.argv[2], float(sys.argv[3]), float(sys.argv[4]), sys.argv[5]
largeur = int(sys.argv[6]) if len(sys.argv) > 6 else 1280
crf = sys.argv[7] if len(sys.argv) > 7 else "20"
fichiers = sorted(glob.glob(dossier + "/frame_*.jpg") + glob.glob(dossier + "/frame_*.png"))
if not fichiers:
    sys.exit("aucune image")
largeur -= largeur % 2

police = ImageFont.load_default(size=22)


def traiter(args):
    i, f, tmp = args
    im = Image.open(f).convert("RGB")
    h = round(im.height * largeur / im.width)
    h -= h % 2
    if im.width != largeur:
        im = im.resize((largeur, h), Image.LANCZOS)
    d = ImageDraw.Draw(im)
    d.rectangle((0, 0, largeur, 34), fill=(0, 0, 0))
    d.text((10, 5), f"{legende}   t = {debut + i / fps:6.2f} s", fill=(255, 255, 255), font=police)
    im.save(f"{tmp}/c_{i:05d}.jpg", quality=96, subsampling=0)


with tempfile.TemporaryDirectory() as tmp:
    with ThreadPoolExecutor(max_workers=4) as pool:
        list(pool.map(traiter, [(i, f, tmp) for i, f in enumerate(fichiers)]))
    subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-loglevel", "error", "-framerate", str(fps), "-i", f"{tmp}/c_%05d.jpg",
                    "-c:v", "libx264", "-preset", "slow", "-pix_fmt", "yuv420p", "-crf", crf, "-movflags", "+faststart", sortie], check=True)
print(sortie, len(fichiers), "images,", round(os.path.getsize(sortie) / 1e6, 2), "Mo")
