FROM node:22-bookworm-slim AS deps

ENV PUPPETEER_SKIP_DOWNLOAD=true

RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        ca-certificates \
        chromium \
        ffmpeg \
        fontconfig \
        fonts-dejavu-core \
        fonts-liberation \
        fonts-noto-core \
    && rm -rf /var/lib/apt/lists/*

FROM deps AS builder
WORKDIR /app
COPY package.json ./
RUN --mount=type=cache,id=npm-motion,target=/root/.npm \
    npm install --no-audit --no-fund
COPY tsconfig.json ./
COPY src/ ./src/
RUN npm run build

FROM deps AS runtime
ENV NODE_ENV=production \
    PORT=8000 \
    VIDEOS_DIR=/videos \
    MAX_CONCURRENT_RENDERS=1 \
    CHROME_PATH=/usr/bin/chromium \
    PUPPETEER_EXECUTABLE_PATH=/usr/bin/chromium \
    PUPPETEER_SKIP_DOWNLOAD=true \
    PRODUCER_CHROME_PATH=/usr/bin/chromium

WORKDIR /app
COPY package.json ./
RUN --mount=type=cache,id=npm-motion,target=/root/.npm \
    npm install --omit=dev --no-audit --no-fund
COPY --from=builder /app/dist ./dist
COPY assets/ ./assets/
RUN mkdir -p /usr/local/share/fonts/custom /videos \
    && cp /app/assets/fonts/*.ttf /usr/local/share/fonts/custom/ \
    && fc-cache -f

EXPOSE 8000
CMD ["node", "dist/index.js"]
