FROM node:24-slim
# poppler-utils: pdftotext (pdf text) and pdftoppm (pdf page pictures)
RUN apt-get update && apt-get install -y --no-install-recommends poppler-utils && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY server.js prompts.json ./
COPY lib ./lib
ENV HOST=0.0.0.0 PORT=3490 LIBRARY_DIR=/library CACHE_DIR=/cache PROMPTS_FILE=/app/prompts.json
EXPOSE 3490
USER node
CMD ["node", "server.js"]
