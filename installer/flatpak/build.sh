#!/bin/sh
# Creates the Flatpak package release/peters-paint-<version>.flatpak
#
# Usage: build.sh [output directory] [repository directory]
# If a repository directory is given, the application is also added to this Flatpak repository.
#
# The package contains the .NET runtime. GTK and libadwaita come from the GNOME
# runtime, which Flatpak downloads from Flathub during the installation. The runtime
# and its SDK are not needed for this script.
#
# Requirements: the .NET SDK, flatpak, ostree, gettext, intltool, appstreamcli with
# its "compose" command (package appstream-compose on Debian and Ubuntu), and glycin-loaders if
# it is used by the installed version of gdk-pixbuf. See also .github/workflows/publish.yml
set -eu

APP_ID=io.github.duke54.PetersPaint
ARCH=x86_64
BRANCH=stable
GNOME_VERSION=50
FLATHUB=https://dl.flathub.org/repo/flathub.flatpakrepo

source_dir=$(cd "$(dirname "$0")/../.." && pwd)
output_dir=${1:-$source_dir/release}
repo_dir=${2:-}

version=$(sed -n 's:.*<InformationalVersion>\(.*\)</InformationalVersion>.*:\1:p' "$source_dir/Directory.Build.props")

# Use the installed version of .NET, like configure.ac
if [ -z "${TargetFramework:-}" ]; then
	TargetFramework=net$(dotnet --version | cut -d . -f 1,2)
	export TargetFramework
fi

work_dir=$(mktemp -d)
trap 'rm -rf "$work_dir"' EXIT
[ -n "$repo_dir" ] || repo_dir=$work_dir/repo

echo "Building Peters Paint $version for $TargetFramework"

dotnet publish "$source_dir/Pinta/Pinta.csproj" --configuration Release -r linux-x64 --self-contained true \
	-p:BuildTranslations=true -p:PublishReadyToRun=true -p:PublishDir="$work_dir/publish"

# Translate the files for the desktop, with the same languages as in Pinta/Pinta.csproj
mkdir "$work_dir/xdg"
LINGUAS="en_AU en_CA en_GB"
export LINGUAS
cp "$source_dir/xdg/peters-paint.1" "$source_dir/xdg/$APP_ID.xml" "$work_dir/xdg"
intltool-merge --quiet --desktop-style --utf8 --cache="$work_dir/cache" "$source_dir/po" \
	"$source_dir/xdg/$APP_ID.desktop.in" "$work_dir/xdg/$APP_ID.desktop"
intltool-merge --quiet --xml-style --utf8 --cache="$work_dir/cache" "$source_dir/po" \
	"$source_dir/xdg/$APP_ID.metainfo.xml.in" "$work_dir/xdg/$APP_ID.metainfo.xml"

# Same result as "flatpak build-init", which only works if the runtime and the SDK are installed
files=$work_dir/app/files
mkdir -p "$files/bin" "$work_dir/app/var"
cat > "$work_dir/app/metadata" <<EOF
[Application]
name=$APP_ID
runtime=org.gnome.Platform/$ARCH/$GNOME_VERSION
sdk=org.gnome.Sdk/$ARCH/$GNOME_VERSION
EOF

dotnet msbuild "$source_dir/installer/linux/install.proj" -nologo -target:Install \
	-p:SourceDir="$work_dir" -p:PublishDir="$work_dir/publish" -p:InstallPrefix="$files"

install -m 755 "$work_dir/publish/Pinta" "$files/lib/peters-paint/Pinta"
ln -s ../lib/peters-paint/Pinta "$files/bin/peters-paint"

mkdir -p "$files/share/licenses/$APP_ID"
cp "$source_dir/license-mit.txt" "$source_dir/license-pdn.txt" "$files/share/licenses/$APP_ID"

# The name, description and icon that are shown by software centers
appstreamcli compose --prefix=/ --origin=$APP_ID --components=$APP_ID --result-root="$files" \
	--data-dir="$files/share/app-info/xmls" --icons-dir="$files/share/app-info/icons/flatpak" \
	--no-net --print-report=on-error "$files"

# The folders are needed because the application opens recent files again,
# /run/media contains memory cards and USB drives.
flatpak build-finish "$work_dir/app" \
	--command=peters-paint \
	--share=ipc \
	--share=network \
	--socket=wayland \
	--socket=fallback-x11 \
	--device=dri \
	--filesystem=home \
	--filesystem=/run/media \
	--filesystem=/media \
	--filesystem=/mnt

# "Not exporting" is reported for the icons that are only used inside of the application
flatpak build-export --arch=$ARCH --subject="Peters Paint $version" "$repo_dir" "$work_dir/app" $BRANCH

mkdir -p "$output_dir"
flatpak build-bundle --arch=$ARCH --runtime-repo=$FLATHUB \
	"$repo_dir" "$output_dir/peters-paint-$version.flatpak" $APP_ID $BRANCH

echo "Created $output_dir/peters-paint-$version.flatpak"
