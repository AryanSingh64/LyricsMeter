# LyricsMeter for Linux

On Debian or Ubuntu, run `sudo apt install ./lyricsmeter_0.1_amd64.deb` from your download folder. Use the `arm64` file on ARM. This also installs Python 3 and playerctl for lyrics.

Extract the archive for your CPU and run `./install.sh --user`. It installs the speed meter in `~/.local/bin` and adds a launcher. From a source checkout, the same command also builds the app with Make and a C compiler.

Run `lyricsmeter --tui` for the live monitor, `--once` for one reading, or `--json` for scripts. Run `--help` for themes, units and interface selection.

With Python 3 and playerctl installed, run `lyricsmeter-media` for lyrics from the active MPRIS player. Use `lyricsmeter-media lyrics` for the full text. Playback commands are `play-pause`, `next` and `previous`. In Waybar, enable `custom/lyrics` and click the line to play or pause.

For a panel, merge the module into your [Waybar config](waybar/config.jsonc) or [Polybar config](polybar/config.ini). Waybar also has an [example style](waybar/style.css).
