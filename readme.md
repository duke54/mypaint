# Peters Paint

Peters Paint is an image editor for Linux with layers, drawing tools, adjustments and effects. It is based on
[Pinta](https://www.pinta-project.com) 3.1.2 and adds features that are familiar from recent versions of Paint.NET.
It is intended for personal use on SteamOS and other Arch-based systems.

Peters Paint is not affiliated with the Pinta project, Paint.NET or dotPDN LLC. The name "Pinta" remains in the
source code (project, assembly and namespace names) so that later Pinta releases can be merged.

The application icon was drawn for Peters Paint.

Copyright (C) 2010 Jonathan Pobst <monkey AT jpobst DOT com>

Peters Paint is based on Pinta, a GTK clone of [Paint.Net 3.0](http://www.getpaint.net/), with support for Linux, Windows, and macOS.

Original Pinta code is licensed under the MIT License:
See `license-mit.txt` for the MIT License

Code from Paint.Net 3.36 is used under the MIT License and retains the
original headers on source files.

See `license-pdn.txt` for Paint.Net's original license.


## Icons are from:

- [Paint.Net 3.0](http://www.getpaint.net/)
Used under [MIT License](http://www.opensource.org/licenses/mit-license.php)

- [Silk icon set](https://github.com/markjames/famfamfam-silk-icons)
Used under [Creative Commons Attribution 3.0 License](http://creativecommons.org/licenses/by/3.0/)

- [Fugue icon set](https://p.yusukekamiyamane.com)
Used under [Creative Commons Attribution 3.0 License](http://creativecommons.org/licenses/by/3.0/)

- Pinta contributors, under the same license as the project itself
(see `Pinta.Resources/icons/pinta-icons.md` for the list of such icons)

## Installing on SteamOS

The Flatpak package also works on other Linux distributions with Flatpak and an x86-64 processor.

- Copy `peters-paint-<version>.flatpak` to the Downloads folder.
- In desktop mode, open Konsole and run:
  - `flatpak install --user -y ~/Downloads/peters-paint-0.5.0.flatpak`
- The first installation also downloads the GNOME runtime (about 420 MB) from Flathub.
- Peters Paint is then in the application menu, in the category Graphics. It can also be started with
  `flatpak run io.github.duke54.PetersPaint`.
- To update, run the same command with the file of the newer version, or use automatic updates.
- To remove it, run `flatpak uninstall --user io.github.duke54.PetersPaint`.

### Automatic updates

If GitHub Pages is activated for this repository (see below), Peters Paint can also be installed from there:

- Remove a version that was installed from a file, the settings are kept:
  `flatpak uninstall --user io.github.duke54.PetersPaint`
- `flatpak install --user https://duke54.github.io/mypaint/peters-paint.flatpakref`

New versions are then offered by Discover, or installed with `flatpak update`.
The source isn't signed, therefore `--user` is required.

Settings and custom shapes are in `~/.var/app/io.github.duke54.PetersPaint/config/PetersPaint`.

## Building the Flatpak package

- `installer/flatpak/build.sh` creates `release/peters-paint-<version>.flatpak`.
- The requirements are listed at the beginning of the script. The GNOME runtime is not needed for building.

## Publishing new versions

The workflow `.github/workflows/publish.yml` creates the Flatpak package and publishes it on GitHub Pages
when the version number in `Directory.Build.props` is changed, or when it is started manually in the Actions tab.
GitHub Pages has to be activated once: Settings > Pages > Source: GitHub Actions.
Everybody can download the published packages.

## Building on Windows

First, install the required GTK-related dependencies:
- Install [MSYS2](https://www.msys2.org)
- From the CLANG64 terminal, run `pacman -S mingw-w64-clang-x86_64-libadwaita mingw-w64-clang-x86_64-webp-pixbuf-loader`.
  - For ARM64 Windows, use the `CLANGARM64` terminal and replace `clang-x86_64` with `clang-aarch64`.

Pinta can then be built by opening `Pinta.sln` in [Visual Studio](https://visualstudio.microsoft.com/).
Ensure that .NET 8 is installed via the Visual Studio installer.

For building on the command line:
- [Install the .NET 8 SDK](https://dotnet.microsoft.com/).
- Build:
  - `dotnet build`
- Run:
  - `dotnet run --project Pinta`

## Building on macOS

- Install .NET 8 and GTK4
  - `brew install dotnet-sdk libadwaita adwaita-icon-theme gettext webp-pixbuf-loader`
  - For Apple Silicon, set `DYLD_LIBRARY_PATH=/opt/homebrew/lib` in the environment so that Pinta can load the GTK libraries
  - For Intel, you may need to set `DYLD_LIBRARY_PATH=/usr/local/lib` when using .NET 9 or higher
- Build:
  - `dotnet build`
- Run:
  - `dotnet run --project Pinta`

## Building on Linux

- Install [.NET 8](https://dotnet.microsoft.com/) following the instructions for your Linux distribution.
- Install other dependencies (instructions are for Ubuntu 22.10, but should be similar for other distros):
  - `sudo apt install autotools-dev autoconf-archive gettext intltool libadwaita-1-dev`
  - Minimum library versions: `gtk` >= 4.18 and `libadwaita` >= 1.7
  - Optional dependencies: `webp-pixbuf-loader`
- Build (option 1, for development and testing):
  - `dotnet build`
  - `dotnet run --project Pinta`
- Build (option 2, for installation):
  - `./autogen.sh`
    - If building from a tarball, run `./configure` instead.
    - Add the `--prefix=<install directory>` argument to install to a directory other than `/usr/local`.
  - `make install`

## Building and Debugging in Docker

Follow the instructions of the corresponding [pinta-virtual-dev-environment](https://github.com/janrothkegel/pinta-virtual-dev-environment) project
