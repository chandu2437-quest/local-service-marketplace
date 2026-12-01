# Build from apps/web:  docker build -f ../../infra/docker/web.Dockerfile --build-arg APP_ENV=staging .
FROM node:24-slim AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
ARG APP_ENV
ENV APP_ENV=$APP_ENV NEXT_TELEMETRY_DISABLED=1
RUN npm run build

FROM node:24-slim
WORKDIR /app
ARG APP_ENV
# SITE_URL, API_BASE_URL and SESSION_SECRET come from the deployment and override the committed file.
ENV APP_ENV=$APP_ENV NODE_ENV=production NEXT_TELEMETRY_DISABLED=1
COPY --from=build --chown=node:node /app ./
USER node
EXPOSE 8080
CMD ["node_modules/.bin/next", "start", "-p", "8080", "-H", "0.0.0.0"]
