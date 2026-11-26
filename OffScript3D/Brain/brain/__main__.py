"""Run the Brain:  python -m brain   (from OffScript3D/Brain)."""

import logging

import uvicorn

from brain.app import create_app
from brain.config import load_settings

if __name__ == "__main__":
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(name)s %(levelname)s %(message)s")
    settings = load_settings()
    uvicorn.run(create_app(settings), host=settings.host, port=settings.port, log_level="warning")
