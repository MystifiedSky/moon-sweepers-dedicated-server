# Moon Sweepers dedicated server: moon-ds + Wine + Xvfb (no GPU, no Steam client).
# The game itself is NOT in the image: mount a prepared game folder (game + BepInEx 6
# IL2CPP + Nexus "MoonSweepers BepInEx Patcher") at /srv/moon/game.
#
# Build from the repository root:  docker build -f docker/Dockerfile -t moon-ds .

# ---------- 1. mod DLLs (MoonDedicated + MoonLoaderCompatibility)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS mod
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /src
COPY mod/ mod/
RUN dotnet restore mod/MoonDedicated --locked-mode \
 && dotnet build -c Release mod/MoonDedicated --no-restore -m:1 \
 && dotnet restore mod/MoonLoaderCompatibility --locked-mode \
 && dotnet build -c Release mod/MoonLoaderCompatibility --no-restore -m:1 \
 && ls -la mod/MoonDedicated.dll mod/MoonLoaderCompatibility.dll

# ---------- 2. moon-ds manager (Rust)
FROM rust:1-bookworm AS manager
WORKDIR /src
COPY Cargo.toml Cargo.lock ./
COPY src/ src/
RUN cargo build --release --locked --bin moon-ds -j 2 && strip target/release/moon-ds

# ---------- 3. Valve Steamworks SDK redistributable (app 1007, Windows files, anonymous)
FROM steamcmd/steamcmd:latest AS redist
RUN steamcmd +@sSteamCmdForcePlatformType windows +force_install_dir /redist \
        +login anonymous +app_update 1007 validate +quit \
 && ls /redist/steamclient64.dll /redist/tier0_s64.dll /redist/vstdlib_s64.dll

# ---------- 4. runtime
FROM debian:trixie-slim
RUN apt-get update \
 && apt-get install -y --no-install-recommends wine wine64 xvfb xauth ca-certificates tini procps \
 && rm -rf /var/lib/apt/lists/* \
 && useradd -m -u 1000 -s /bin/bash moon \
 && mkdir -p /srv/moon/game /srv/moon/data \
 && chown -R moon:moon /srv/moon
COPY --from=manager /src/target/release/moon-ds /opt/moon/moon-ds
COPY --from=mod /src/mod/MoonDedicated.dll /src/mod/MoonLoaderCompatibility.dll /opt/moon/mod/
COPY --from=redist /redist/steamclient64.dll /redist/tier0_s64.dll /redist/vstdlib_s64.dll /opt/moon/redist/
COPY docker/entrypoint.sh /opt/moon/entrypoint.sh
RUN chmod 755 /opt/moon/entrypoint.sh /opt/moon/moon-ds

ENV MOON_GAME_DIR=/srv/moon/game \
    MOON_DATA_DIR=/srv/moon/data \
    MOON_STEAM_REDIST_DIR=/opt/moon/redist \
    MOON_WINE=wine \
    MOON_GAME_PORT=27025 \
    MOON_QUERY_PORT=27026

USER moon
WORKDIR /srv/moon/data
VOLUME ["/srv/moon/game", "/srv/moon/data"]
EXPOSE 27025/udp 27026/udp
# tini forwards SIGTERM: moon-ds treats it as `stop` (save, backup, exit).
STOPSIGNAL SIGTERM
ENTRYPOINT ["/usr/bin/tini", "--", "/opt/moon/entrypoint.sh"]
CMD ["serve"]
