#!/usr/bin/env bash
# Turns a Raspberry Pi (Raspberry Pi OS with desktop, Bookworm or newer) into a SigmaHub signage player:
# auto-login to the desktop, start Chromium full screen on the player page at boot, sound allowed without a key press,
# no screen blanking, restart Chromium if it ever closes. Run once on the Pi as the normal user (not root):
#
#   ./setup-kiosk.sh http://<server>/tv
#
# Then reboot. The TV shows a 6-digit code; pair it in Admin → Signage → Screens.
set -euo pipefail

URL="${1:-}"
if [ -z "$URL" ]; then
  echo "Usage: $0 http://<server>/tv" >&2
  exit 1
fi
if [ "$(id -u)" = 0 ]; then
  echo "Run as the desktop user (e.g. pi), not root; the script uses sudo where needed." >&2
  exit 1
fi

echo "==> Packages"
sudo apt-get update -y
if apt-cache show chromium >/dev/null 2>&1; then BROWSER_PKG=chromium; else BROWSER_PKG=chromium-browser; fi
sudo apt-get install -y "$BROWSER_PKG" curl

echo "==> Desktop auto-login, no screen blanking"
if command -v raspi-config >/dev/null 2>&1; then
  sudo raspi-config nonint do_boot_behaviour B4   # desktop, auto-login
  sudo raspi-config nonint do_blanking 1          # 1 = blanking off
fi

echo "==> Player launcher"
LAUNCHER="$HOME/sigma-kiosk.sh"
cat > "$LAUNCHER" <<EOF
#!/usr/bin/env bash
# Started at login (see ~/.config/autostart and ~/.config/labwc/autostart). Only one copy runs.
exec 9>/tmp/sigma-kiosk.lock
flock -n 9 || exit 0
URL="$URL"
BIN="\$(command -v chromium || command -v chromium-browser)"
PREFS="\$HOME/.config/chromium/Default/Preferences"
# X11 sessions: keep the screen on.
if [ -n "\${DISPLAY:-}" ] && command -v xset >/dev/null 2>&1; then xset s off; xset -dpms; xset s noblank; fi
# Wait for the server (TVs often boot faster than the network).
for i in \$(seq 1 60); do curl -fsS -o /dev/null --max-time 3 "\$URL" && break; sleep 5; done
while true; do
  # A power cut leaves "exited_cleanly: false", which makes Chromium show a "Restore pages?" bubble.
  [ -f "\$PREFS" ] && sed -i 's/"exited_cleanly":false/"exited_cleanly":true/; s/"exit_type":"[^"]*"/"exit_type":"Normal"/' "\$PREFS"
  "\$BIN" --kiosk --noerrdialogs --disable-infobars --disable-session-crashed-bubble --no-first-run \\
    --autoplay-policy=no-user-gesture-required --check-for-update-interval=31536000 \\
    --disable-features=Translate,TranslateUI --overscroll-history-navigation=0 --password-store=basic "\$URL"
  sleep 5
done
EOF
chmod +x "$LAUNCHER"

echo "==> Autostart"
mkdir -p "$HOME/.config/autostart"
cat > "$HOME/.config/autostart/sigma-kiosk.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=SigmaHub signage
Exec=$LAUNCHER
X-GNOME-Autostart-enabled=true
EOF
# labwc (Wayland, default on recent Raspberry Pi OS) reads its own autostart file. The lock keeps it to one copy.
mkdir -p "$HOME/.config/labwc"
touch "$HOME/.config/labwc/autostart"
grep -qF "$LAUNCHER" "$HOME/.config/labwc/autostart" || echo "$LAUNCHER &" >> "$HOME/.config/labwc/autostart"

echo
echo "Done. Reboot with: sudo reboot"
echo "The screen opens $URL by itself; pair it in Admin → Signage → Screens."
