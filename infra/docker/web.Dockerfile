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

ENV PROCESSLENS_DATA_MODE=Synthetic \
    PROCESSLENS_SYNTHETIC_DATA=true

LABEL org.opencontainers.image.title="ProcessLens Web" \
      org.opencontainers.image.description="Synthetic equipment-data and SPC dashboard; contains no real factory data" \
      com.processlens.data-mode="synthetic"

EXPOSE 80
HEALTHCHECK --interval=10s --timeout=3s --start-period=5s --retries=5 \
  CMD wget -q -O /dev/null http://127.0.0.1/healthz || exit 1
