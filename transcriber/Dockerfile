FROM python:3.11-slim AS base

ENV PYTHONUNBUFFERED=1

RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

FROM base AS deps

COPY requirements.txt /app/requirements.txt
RUN --mount=type=cache,id=pip,target=/root/.cache/pip \
    pip install -r /app/requirements.txt

FROM base AS runtime

COPY --from=deps /usr/local /usr/local

COPY main.py /app/main.py
COPY diarization.py /app/diarization.py

EXPOSE 8000

CMD ["uvicorn", "main:app", "--host", "0.0.0.0", "--port", "8000"]
