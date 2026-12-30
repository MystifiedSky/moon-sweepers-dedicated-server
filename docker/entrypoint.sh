#!/bin/sh
# moon-ds container entrypoint. Settings come from MOON_* environment variables
# (see server.properties.example); an optional /srv/moon/data/server.properties is used too.
set -e

if [ ! -f "$MOON_GAME_DIR/MoonSweepers.exe" ]; then
    echo "[entrypoint] $MOON_GAME_DIR/MoonSweepers.exe not found: mount a prepared game folder (game + BepInEx + Nexus patcher) there." >&2
    exit 2
fi

cmd="${1:-serve}"
shift 2>/dev/null || true

case "$cmd" in
    serve|check)
        if [ -f /srv/moon/data/server.properties ]; then
            exec /opt/moon/moon-ds "$cmd" --config /srv/moon/data/server.properties "$@"
        fi
        exec /opt/moon/moon-ds "$cmd" "$@"
        ;;
    *)
        exec /opt/moon/moon-ds "$cmd" "$@"
        ;;
esac
