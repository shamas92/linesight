# syntax=docker/dockerfile:1
FROM node:22-alpine AS build
WORKDIR /src

COPY apps/web/package.json apps/web/package-lock.json ./
RUN npm ci

COPY apps/web/ ./
# The browser calls same-origin /api; nginx proxies it to the API service.
ARG VITE_API_BASE_URL=/api
ENV VITE_API_BASE_URL=${VITE_API_BASE_URL}
RUN npm run build

FROM nginx:1.27-alpine AS runtime

COPY infra/docker/web.nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/dist /usr/share/nginx/html

ENV LINESIGHT_DATA_MODE=Synthetic \
    LINESIGHT_SYNTHETIC_DATA=true \
    PORT=80 \
    API_UPSTREAM=http://api:8080

LABEL org.opencontainers.image.title="LineSight Web" \
      org.opencontainers.image.description="Synthetic equipment-data and SPC dashboard; contains no real factory data" \
      com.linesight.data-mode="synthetic"

EXPOSE 80
HEALTHCHECK --interval=10s --timeout=3s --start-period=5s --retries=5 \
  CMD wget -q -O /dev/null http://127.0.0.1/healthz || exit 1

# Substitute PORT/API_UPSTREAM so the same image runs under Compose
# (80, http://api:8080) and on hosts that assign a port (e.g. Render: $PORT,
# API_UPSTREAM=https://<api-service>.onrender.com).
CMD ["sh", "-c", "envsubst '$PORT $API_UPSTREAM' < /etc/nginx/conf.d/default.conf > /tmp/default.conf && mv /tmp/default.conf /etc/nginx/conf.d/default.conf && exec nginx -g 'daemon off;'"]
