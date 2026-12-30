#!/usr/bin/env bash
# Starts a real Jellyfin server with the plugin and made-up sample videos, then checks the plugin against it.
# Usage: tests/integration/run.sh path/to/Jellyfin.Plugin.OnThisDay.dll
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
DLL="$(realpath "${1:?path to the plugin dll}")"
WORK="$HERE/work"
NAME="otd-jellyfin"
PORT="${JELLYFIN_PORT:-8096}"
ZONE="America/New_York"

WANTED="${JELLYFIN_VERSION:-12.4}"
IMAGE="${JELLYFIN_IMAGE:-}"
if [ -z "$IMAGE" ]; then
  for candidate in "jellyfin/jellyfin:$WANTED" "jellyfin/jellyfin:$WANTED.0" "ghcr.io/jellyfin/jellyfin:$WANTED" "ghcr.io/jellyfin/jellyfin:$WANTED.0"; do
    if docker pull -q "$candidate" >/dev/null 2>&1; then IMAGE="$candidate"; break; fi
  done
fi
if [ -z "$IMAGE" ]; then echo "Could not pull a Jellyfin $WANTED image"; exit 1; fi
echo "Jellyfin image: $IMAGE"

docker rm -f "$NAME" >/dev/null 2>&1 || true
sudo rm -rf "$WORK" 2>/dev/null || rm -rf "$WORK"
mkdir -p "$WORK/media" "$WORK/config/plugins/OnThisDay_1.0.0.0" "$WORK/cache"
cp "$DLL" "$WORK/config/plugins/OnThisDay_1.0.0.0/"

# Optionally add the plugins people commonly run next to this one, fetched from their own catalogs.
if [ "${WITH_OTHER_PLUGINS:-0}" = "1" ]; then
  python3 "$HERE/get_plugin.py" "https://raw.githubusercontent.com/n00bcodr/jellyfin-plugins/main/manifest.json" \
    "JavaScript Injector" "$WANTED.0.0" "$WORK/config/plugins"
  python3 "$HERE/get_plugin.py" "https://www.iamparadox.dev/jellyfin/plugins/manifest.json" \
    "File Transformation" "$WANTED.0.0" "$WORK/config/plugins" || echo "File Transformation could not be fetched; going on without it"
fi

ffmpeg_in_image() {
  docker run --rm --entrypoint /usr/lib/jellyfin-ffmpeg/ffmpeg -v "$WORK/media:/media" "$IMAGE" -hide_banner -loglevel error -y "$@"
}

# One tiny sample clip; every test video is a copy of it.
ffmpeg_in_image -f lavfi -i "testsrc=duration=3:size=320x180:rate=10" -f lavfi -i "sine=frequency=440:duration=3" \
  -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest /media/base.mp4
ffmpeg_in_image -f lavfi -i "testsrc2=duration=3:size=180x320:rate=10" -f lavfi -i "sine=frequency=660:duration=3" \
  -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest /media/base_tall.mp4

TZ="$ZONE" python3 "$HERE/make_media.py" "$WORK/media" > "$WORK/expected.json"
cat "$WORK/expected.json"

# Videos with a date recorded inside the file itself.
STAMPS="$(python3 -c "import json,sys; d=json.load(open(sys.argv[1])); print(d['recorded_stamp']); print(d['ripped_stamp'])" "$WORK/expected.json")"
RECORDED="$(echo "$STAMPS" | sed -n 1p)"
RIPPED="$(echo "$STAMPS" | sed -n 2p)"
ffmpeg_in_image -i /media/base.mp4 -c copy -metadata "creation_time=$RECORDED" "/media/home/Beach trip.mp4"
ffmpeg_in_image -i /media/base.mp4 -c copy -metadata "creation_time=$RIPPED" "/media/movies/Ripped No Info (2004)/Ripped No Info (2004).mkv"

# Artwork, the way a real library has it: a poster and a wide picture for one movie, a poster only for one show,
# and a still for one episode. Home videos get theirs from the video itself.
ffmpeg_in_image -f lavfi -i "testsrc2=size=400x600:rate=1" -frames:v 1 "/media/movies/On Day Movie (1996)/poster.jpg"
ffmpeg_in_image -f lavfi -i "smptebars=size=640x360:rate=1" -frames:v 1 "/media/movies/On Day Movie (1996)/backdrop.jpg"
ffmpeg_in_image -f lavfi -i "testsrc2=size=400x600:rate=1" -frames:v 1 "/media/shows/Premiere Show (1996)/poster.jpg"
ffmpeg_in_image -f lavfi -i "mandelbrot=size=640x360:rate=1" -frames:v 1 "/media/shows/Test Show (1992)/Season 01/Test Show S01E01-thumb.jpg"

docker run -d --name "$NAME" -p "$PORT:8096" -e TZ="$ZONE" \
  -v "$WORK/config:/config" -v "$WORK/cache:/cache" -v "$WORK/media:/media:ro" "$IMAGE" >/dev/null

finish() {
  code=$?
  if [ "$code" -ne 0 ]; then
    echo "===== Jellyfin log (last 200 lines) ====="
    docker logs "$NAME" 2>&1 | tail -200 || true
  fi
  if [ "${KEEP_SERVER:-0}" != "1" ]; then docker rm -f "$NAME" >/dev/null 2>&1 || true; fi
  exit "$code"
}
trap finish EXIT

TZ="$ZONE" python3 "$HERE/check.py" "http://localhost:$PORT" "$WORK/expected.json"
echo "===== plugin lines from the Jellyfin log ====="
docker logs "$NAME" 2>&1 | grep -i "on this day\|OnThisDay" | tail -40 || true
