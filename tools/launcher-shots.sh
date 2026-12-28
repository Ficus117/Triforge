#!/bin/bash
# Pictures of the launcher's pages without its window (Git Bash): its HTML (src/Triforge.Launcher/ui) in a hidden
# Chrome, fed with the real state of a game copy (the launcher's --TF_STATE: profiles, mods, game files, icons inline,
# and what the program would answer about the mods, the catalogue and the news); the buttons' other requests go
# nowhere. The real window (the system's web view) is for looking at by hand: it does not draw on the tests' hidden
# desktop.
# Usage: tools/launcher-shots.sh [OPTION...] OUT_DIR [PAGE...]
#   pages: home profiles profile/<id> profile/<id>/mods mods mod/<id> browse cmod/<id> modv/<id> tools data settings
#          (default: home profiles)
#   --game=<game folder>      the game copy whose state is shown (default local/tf_autotest)
#   --size=<width>,<height>   the page's size (default 1280,800)
#   --catalog=<file or url>   the mod catalogue to show (the launcher's --CATALOG); --allow-local: http on 127.0.0.1
#   --news=<file or url>      the news to show (the launcher's --NEWS)
#   --language=<file.po>      the pages in that language (src/Triforge/Languages)
#   --phone                   the pages as a phone shows them (500,1110 unless --size: Chrome makes none narrower)
#   --keep                    only prepare the pages (local/launcher-ui/index.html), take no picture
# The copy of the pages is made still (no opening picture, no animation), so that a picture shows the page as it ends.
R=$(cd "$(dirname "$0")/.." && pwd)
G=$R/local/tf_autotest
size=1280,800
phone=
extra=()
keep=
while [ "${1#--}" != "$1" ]; do
  case "$1" in
    --game=*) G=${1#--game=} ;;
    --size=*) size=${1#--size=} ;;
    --catalog=*) v=${1#--catalog=}; case "$v" in *://*) ;; *) v=$(cygpath -w "$v") ;; esac; extra+=("--CATALOG=$v") ;;
    --news=*) v=${1#--news=}; case "$v" in *://*) ;; *) v=$(cygpath -w "$v") ;; esac; extra+=("--NEWS=$v") ;;
    --language=*) extra+=("--LANGUAGE=$(cygpath -w "${1#--language=}")") ;;
    --allow-local) extra+=("--ALLOW_LOCAL") ;;
    --phone) phone=1; size=500,1110 ;;
    --keep) keep=1 ;;
    *) echo "unknown option $1"; exit 2 ;;
  esac
  shift
done
out=$1; shift
[ -n "$out" ] || { echo "usage: tools/launcher-shots.sh [OPTION...] OUT_DIR [PAGE...]"; exit 2; }
pages=${*:-home profiles}
L=$R/src/Triforge.Launcher/bin/Debug/net9.0/TriforgeLauncher.exe
CH="/c/Program Files/Google/Chrome/Application/chrome.exe"
W=$R/local/launcher-ui
[ -d "$G" ] || { echo "no game folder: $G"; exit 1; }
mkdir -p "$out" && out=$(cd "$out" && pwd)
rm -rf "$W" && mkdir -p "$W/img" "$W/fonts"
cp -r "$R"/src/Triforge.Launcher/ui/. "$W/"
printf '\n#splash{display:none!important} *{animation:none!important;transition:none!important}\n' >> "$W/app.css"
"$L" "--GAME=$(cygpath -w "$G")" "--TF_STATE=$(cygpath -w "$W/mock.js")" "${extra[@]}" || { echo "no state"; exit 1; }
[ -z "$phone" ] || { sed -i 's/"system":"[a-z]*"/"system":"android"/' "$W/mock.js"; sed -i 's/<html lang="en">/<html lang="en" class="android">/; /pad\.js/d' "$W/index.html"; }
[ -n "$keep" ] && { echo "$W/index.html"; exit 0; }
for p in $pages; do
  n=${p//\//_}
  "$CH" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --user-data-dir="$(cygpath -w "$W/chrome")" \
    --window-size=$size --virtual-time-budget=4000 --screenshot="$(cygpath -w "$out/launcher_$n.png")" \
    "file:///$(cygpath -m "$W/index.html")#$p" >/dev/null 2>&1
  echo "$out/launcher_$n.png"
done
