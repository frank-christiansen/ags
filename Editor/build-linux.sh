#!/bin/sh
# Builds the AGS Editor for Linux, along with the engine that it uses to run
# and to package games. The result may be started in place, or copied elsewhere.
#
# Usage: Editor/build-linux.sh [--no-download] [OUTPUT_DIR]
#
#   --no-download   do not download game templates and the manual
#   OUTPUT_DIR      where to copy the finished Editor;
#                   default is Solutions/.build/linux-editor
#
# Requirements on Debian and Ubuntu:
#   build-essential cmake ninja-build pkg-config curl unzip
#   libsdl2-dev libcairo2-dev libpango1.0-dev mono-complete
set -e

DOWNLOAD=1
if [ "$1" = "--no-download" ]; then
    DOWNLOAD=0
    shift
fi

ROOT=$(cd "$(dirname "$0")/.." && pwd)
OUTPUT=${1:-"$ROOT/Solutions/.build/linux-editor"}
NATIVE_DIR="$ROOT/Solutions/.build/linux-native"
MANAGED_DIR="$ROOT/Solutions/.build/x64/Release"
PACKAGES_DIR="$ROOT/Solutions/packages"

for tool in cmake ninja pkg-config curl unzip mono xbuild; do
    if ! command -v "$tool" > /dev/null; then
        echo "Error: '$tool' is not found, see the list of requirements in $0" >&2
        exit 1
    fi
done

# get_package NAME VERSION
get_package() {
    dir="$PACKAGES_DIR/$1.$2"
    if [ ! -d "$dir" ]; then
        name=$(echo "$1" | tr '[:upper:]' '[:lower:]')
        mkdir -p "$PACKAGES_DIR"
        curl -fsSL "https://api.nuget.org/v3-flatcontainer/$name/$2/$name.$2.nupkg" -o "$dir.nupkg"
        unzip -q "$dir.nupkg" -d "$dir.tmp"
        mv "$dir.tmp" "$dir"
        rm "$dir.nupkg"
    fi
}

echo "== Getting NuGet packages"
sed -n 's/.*<package id="\([^"]*\)" version="\([^"]*\)".*/\1 \2/p' \
    "$ROOT/Editor/AGS.Editor/packages.config" "$ROOT/Editor/AGS.Types/packages.config" | sort -u | while read -r id version; do
    get_package "$id" "$version"
done

echo "== Building native libraries and the engine"
cmake -S "$ROOT" -B "$NATIVE_DIR" -G Ninja -DCMAKE_BUILD_TYPE=Release \
    -DAGS_USE_LOCAL_SDL2=ON -DAGS_BUILD_EDITOR_NATIVE=ON \
    -DCMAKE_BUILD_RPATH='$ORIGIN/lib64'
cmake --build "$NATIVE_DIR" --target ags agsnative agsscintilla

echo "== Building the Editor"
xbuild /nologo /verbosity:quiet /p:Configuration=Release /p:Platform=x64 \
    "$ROOT/Editor/AGS.Editor/AGSEditor.csproj"

echo "== Copying to $OUTPUT"
mkdir -p "$OUTPUT/Linux/lib64" "$OUTPUT/Linux/licenses" "$OUTPUT/Templates"
for file in "$MANAGED_DIR"/*.exe "$MANAGED_DIR"/*.dll "$MANAGED_DIR"/*.so "$MANAGED_DIR"/*.config "$MANAGED_DIR"/*.spr; do
    if [ -f "$file" ] && [ ! -L "$file" ]; then
        cp "$file" "$OUTPUT/"
    fi
done
cp "$NATIVE_DIR/Editor/AGS.Native.Mono/libagsnative.so" \
    "$NATIVE_DIR/Editor/scintilla/mono/libagsscintilla.so" \
    "$NATIVE_DIR/ags" "$OUTPUT/"
cp "$NATIVE_DIR/ags" "$OUTPUT/Linux/ags64"
cp "$ROOT/Copyright.txt" "$OUTPUT/Linux/licenses/ags-copyright"
sdl=$(ldd "$NATIVE_DIR/ags" | sed -n 's/.*libSDL2-2.0.so.0 => \([^ ]*\).*/\1/p')
if [ -n "$sdl" ]; then
    cp -L "$sdl" "$OUTPUT/Linux/lib64/libSDL2-2.0.so.0"
    if [ -f /usr/share/doc/libsdl2-2.0-0/copyright ]; then
        cp /usr/share/doc/libsdl2-2.0-0/copyright "$OUTPUT/Linux/licenses/libSDL2-2.0-copyright"
    fi
fi

cat > "$OUTPUT/ags-editor" << 'EOF'
#!/bin/sh
dir=$(dirname "$(readlink -f "$0")")
exec mono "$dir/AGSEditor.exe" "$@"
EOF
chmod +x "$OUTPUT/ags-editor"

if [ "$DOWNLOAD" = 1 ]; then
    echo "== Getting game templates and the manual"
    if curl -fsSL https://github.com/adventuregamestudio/ags-templates/archive/refs/heads/master.tar.gz -o "$NATIVE_DIR/templates.tar.gz"; then
        rm -rf "$NATIVE_DIR/templates"
        mkdir "$NATIVE_DIR/templates"
        tar -xzf "$NATIVE_DIR/templates.tar.gz" -C "$NATIVE_DIR/templates"
        find "$NATIVE_DIR/templates" -name '*.agt' -exec cp {} "$OUTPUT/Templates/" \;
    else
        echo "Warning: could not download game templates, place *.agt files into $OUTPUT/Templates" >&2
    fi
    curl -fsSL https://github.com/adventuregamestudio/ags-manual/releases/latest/download/ags-help.chm -o "$OUTPUT/ags-help.chm" ||
        echo "Warning: could not download the manual" >&2
fi

echo "== Done, start the Editor with $OUTPUT/ags-editor"
