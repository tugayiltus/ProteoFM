# Caddy with the rate limit module and the built web client. Build from the repository root: tools/server.sh build
FROM node:26.9.0-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json web/.npmrc ./
RUN npm ci --ignore-scripts
COPY web ./
RUN npm run build

FROM caddy:2.11.9-builder-alpine AS caddy
# The release v0.1.0 cannot group IPv6 addresses by network, this later commit can.
# The builder would give the program the right to open ports below 1024. compose.yaml takes all rights away, and Linux
# then refuses to start a program that asks for one. The ports in the container are higher, so it needs none.
RUN XCADDY_SETCAP=0 xcaddy build v2.11.9 --with github.com/mholt/caddy-ratelimit@v0.1.1-0.20260612195517-5625512f24f6

FROM caddy:2.11.9-alpine
RUN adduser -D -H -u 1000 gateway && chown -R gateway:gateway /data /config
COPY --from=caddy /usr/bin/caddy /usr/bin/caddy
COPY deploy/Caddyfile /etc/caddy/Caddyfile
COPY --from=web /web/dist /srv
USER gateway
