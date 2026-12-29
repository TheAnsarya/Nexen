#!/bin/bash
set -e

export PUBLISHFLAGS="-r linux-arm64 --no-self-contained -p:PublishSingleFile=true -p:PublishReadyToRun=true"
make -j$(nproc) -O LTO=true STATICLINK=true SYSTEM_LIBEVDEV=false

curl -SL https://github.com/AppImage/AppImageKit/releases/download/continuous/appimagetool-aarch64.AppImage -o appimagetool

mkdir -p AppDir/usr/bin
cp bin/linux-arm64/Release/linux-arm64/publish/Nexen AppDir/usr/bin
chmod +x AppDir/usr/bin
ln -sr AppDir/usr/bin/Nexen AppDir/AppRun

cp Linux/appimage/Nexen.48x48.png AppDir/Nexen.png
cp Linux/appimage/Nexen.desktop AppDir/Nexen.desktop
mkdir -p AppDir/usr/share/applications && cp ./AppDir/Nexen.desktop ./AppDir/usr/share/applications
mkdir -p AppDir/usr/share/icons && cp ./AppDir/Nexen.png ./AppDir/usr/share/icons
mkdir -p AppDir/usr/share/icons/hicolor/48x48/apps && cp ./AppDir/Nexen.png ./AppDir/usr/share/icons/hicolor/48x48/apps

chmod a+x appimagetool
./appimagetool AppDir/ Nexen.AppImage
