FROM alpine:3.23 AS builder
RUN apk update && apk add nodejs-current npm
RUN corepack enable
WORKDIR /app
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY Web/package.json ./Web/package.json
COPY Web/proxy/package.json ./Web/proxy/package.json
RUN corepack pnpm --filter kafe-web install --frozen-lockfile
COPY ./Web ./Web
RUN corepack pnpm --dir Web run build

FROM nginx:alpine
RUN mkdir /app
COPY --from=builder /app/Web/build /app
COPY --from=builder /app/Web/nginx.conf /etc/nginx/nginx.conf
