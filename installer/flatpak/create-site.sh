#!/bin/sh
# Creates a folder with a Flatpak repository for a web server, so that installed copies of
# Peters Paint are updated by Flatpak (e.g. in the software center Discover of SteamOS).
#
# Usage: create-site.sh <new folder> <address of this folder on the web server>
#
# The repository isn't signed, so its address has to start with https. Flatpak only accepts such a
# repository for the installation of a single user (flatpak install --user).
#
# Requirements: see build.sh
set -eu

APP_ID=io.github.duke54.PetersPaint
BRANCH=stable
FLATHUB=https://dl.flathub.org/repo/flathub.flatpakrepo

script_dir=$(cd "$(dirname "$0")" && pwd)
site_dir=$1
url=${2%/}

mkdir "$site_dir"
site_dir=$(cd "$site_dir" && pwd)

"$script_dir/build.sh" "$site_dir" "$site_dir/repo"

# The delta makes it possible to download the application as a few files instead of hundreds
flatpak build-update-repo --title="Peters Paint" --homepage="$url" --default-branch=$BRANCH \
	--generate-static-deltas "$site_dir/repo"

cat > "$site_dir/peters-paint.flatpakref" <<EOF
[Flatpak Ref]
Name=$APP_ID
Branch=$BRANCH
Title=Peters Paint
IsRuntime=false
Url=$url/repo/
SuggestRemoteName=peters-paint
RuntimeRepo=$FLATHUB
EOF

package=$(basename "$site_dir"/peters-paint-*.flatpak)
version=${package#peters-paint-}
version=${version%.flatpak}

cp "$script_dir/../../Pinta.Resources/icons/hicolor/scalable/apps/$APP_ID.svg" "$site_dir/icon.svg"

cat > "$site_dir/index.html" <<EOF
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Peters Paint</title>
<link rel="icon" href="icon.svg">
<style>
body { max-width: 42rem; margin: 3rem auto; padding: 0 1rem; font: 1rem/1.5 system-ui, sans-serif; color: #e8e8e8; background: #2b2b2b; }
img { width: 6rem; }
a { color: #7db8f0; }
pre { padding: 0.8rem; overflow-x: auto; background: #1c1c1c; border-radius: 0.3rem; }
</style>
</head>
<body>
<img src="icon.svg" alt="">
<h1>Peters Paint $version</h1>
<p>An image editor for Linux, based on Pinta. Installation on SteamOS and other systems with Flatpak
and an x86-64 processor (on SteamOS in the desktop mode, with the application Konsole):</p>
<pre>flatpak install --user $url/peters-paint.flatpakref</pre>
<p>New versions are then offered by the software center (Discover on SteamOS), or installed with:</p>
<pre>flatpak update</pre>
<p>Without automatic updates: <a href="$package">$package</a></p>
</body>
</html>
EOF

echo "Created $site_dir for $url"
