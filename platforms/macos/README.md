# LyricsMeter for macOS

Show upload and download speeds in the menu bar on macOS 12 or later. Click the meter for the graph or right-click for themes and units.

On a Mac with Xcode Command Line Tools, run `bash platforms/macos/build_macos.sh` from the repository root. Open `platforms/macos/build/LyricsMeter-macOS.pkg` to install in Applications. The build also creates a portable ZIP. Both support Intel and Apple Silicon.

Local builds use an ad-hoc app signature.

The build-and-install ZIP includes the source. Extract it and double-click **Install.command** on the Mac to compile both CPU versions and open the package installer.

Open **Music** in the meter and allow Automation access for Music or Spotify. The panel follows the current line and offers full lyrics, previous, play/pause and next.
