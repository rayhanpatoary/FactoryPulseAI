# syntax=docker/dockerfile:1
FROM node:24-bookworm-slim AS build
WORKDIR /source
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY angular.json tsconfig*.json ./
COPY src/ src/
RUN npm run build

FROM ghcr.io/nginx/nginx-unprivileged:1.30-alpine-slim
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /source/dist/browser/ /usr/share/nginx/html/
EXPOSE 8443
