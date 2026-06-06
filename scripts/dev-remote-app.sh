#!/usr/bin/env bash
#
# WinWork Dev Environment Launcher
# Starts MySQL (Docker), Flask backend, and React frontend in parallel.
# Press Ctrl+C to stop all services.
#
# Prerequisites: Docker, Python 3.12+, Node.js 18+, pip, npm
#
# Usage:
#   ./dev-remote-app.sh                  # Start everything
#   ./dev-remote-app.sh --skip-docker    # Skip MySQL (already running)
#   ./dev-remote-app.sh --skip-backend   # Skip Flask API
#   ./dev-remote-app.sh --skip-frontend  # Skip React dev server
#   ./dev-remote-app.sh --build          # Build frontend instead of dev server

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BACKEND_DIR="$(dirname "$SCRIPT_DIR")/apps/web"
FRONTEND_DIR="$BACKEND_DIR/frontend"

SKIP_DOCKER=false
SKIP_BACKEND=false
SKIP_FRONTEND=false
BUILD_FRONTEND=false

# ── Parse args ──
while [[ $# -gt 0 ]]; do
    case $1 in
        --skip-docker)   SKIP_DOCKER=true;   shift ;;
        --skip-backend)  SKIP_BACKEND=true;  shift ;;
        --skip-frontend) SKIP_FRONTEND=true; shift ;;
        --build)         BUILD_FRONTEND=true; shift ;;
        -h|--help)
            echo "Usage: $0 [--skip-docker] [--skip-backend] [--skip-frontend] [--build]"
            exit 0 ;;
        *) echo "Unknown option: $1"; exit 1 ;;
    esac
done

# ── Colors ──
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
CYAN='\033[0;36m'
MAGENTA='\033[0;35m'
GRAY='\033[0;90m'
NC='\033[0m' # No Color

step()  { echo -e "\n${CYAN}▶ $1${NC}"; }
ok()    { echo -e "  ${GREEN}✓ $1${NC}"; }
warn()  { echo -e "  ${YELLOW}⚠ $1${NC}"; }
err()   { echo -e "  ${RED}✗ $1${NC}"; }

# ── Track PIDs for cleanup ──
PIDS=()

cleanup() {
    echo ""
    step "Shutting down..."

    # Kill background processes
    for pid in "${PIDS[@]}"; do
        if kill -0 "$pid" 2>/dev/null; then
            kill "$pid" 2>/dev/null
            wait "$pid" 2>/dev/null
            ok "Stopped process $pid"
        fi
    done

    # Stop Docker containers
    if [ "$SKIP_DOCKER" = false ]; then
        echo -e "  ${GRAY}Stopping Docker containers...${NC}"
        cd "$BACKEND_DIR"
        if command -v docker compose &>/dev/null; then
            docker compose stop db 2>/dev/null || true
        else
            docker-compose stop db 2>/dev/null || true
        fi
        ok "MySQL container stopped"
    fi

    echo -e "\n${GREEN}All services stopped.${NC}\n"
    exit 0
}

trap cleanup SIGINT SIGTERM

# ── Banner ──
echo -e "\n${MAGENTA}╔══════════════════════════════════════════╗${NC}"
echo -e "${MAGENTA}║   WinWork Dev Environment Launcher       ║${NC}"
echo -e "${MAGENTA}╚══════════════════════════════════════════╝${NC}"

# ── Prerequisite checks ──
step "Checking prerequisites..."

if [ "$SKIP_DOCKER" = false ]; then
    if ! command -v docker &>/dev/null; then
        err "Docker not found. Install Docker or use --skip-docker."
        exit 1
    fi
    if ! docker info &>/dev/null 2>&1; then
        err "Docker daemon is not running. Start Docker first."
        exit 1
    fi
    ok "Docker"
fi

if [ "$SKIP_BACKEND" = false ]; then
    if ! command -v python3 &>/dev/null && ! command -v python &>/dev/null; then
        err "Python not found. Install Python 3.12+."
        exit 1
    fi
    # Prefer python3, fall back to python
    PYTHON_CMD="python3"
    if ! command -v python3 &>/dev/null; then
        PYTHON_CMD="python"
    fi
    PY_VER=$($PYTHON_CMD --version 2>&1)
    ok "Python ($PY_VER)"
fi

if [ "$SKIP_FRONTEND" = false ]; then
    if ! command -v node &>/dev/null; then
        err "Node.js not found. Install Node.js 18+."
        exit 1
    fi
    if ! command -v npm &>/dev/null; then
        err "npm not found."
        exit 1
    fi
    NODE_VER=$(node --version 2>&1)
    ok "Node.js ($NODE_VER)"
fi

# ── 1. Docker Compose — MySQL ──
if [ "$SKIP_DOCKER" = false ]; then
    step "Starting MySQL (Docker Compose)..."
    cd "$BACKEND_DIR"

    # Start only the db service
    if command -v docker compose &>/dev/null; then
        docker compose up -d db 2>/dev/null
    else
        docker-compose up -d db 2>/dev/null
    fi
    ok "MySQL container starting on port 3306"

    # Wait for MySQL to be healthy
    echo -ne "  ${GRAY}Waiting for MySQL to be ready..."
    MAX_WAIT=60
    WAITED=0
    while [ $WAITED -lt $MAX_WAIT ]; do
        HEALTH=$(docker inspect --format='{{.State.Health.Status}}' winwork-mysql 2>/dev/null || echo "unknown")
        if [ "$HEALTH" = "healthy" ]; then
            echo -e " ready!${NC}"
            break
        fi
        sleep 2
        WAITED=$((WAITED + 2))
        echo -n "."
    done
    if [ $WAITED -ge $MAX_WAIT ]; then
        echo -e "${NC}"
        warn "MySQL health check timed out after ${MAX_WAIT}s — continuing anyway"
    fi
fi

# ── 2. Flask Backend ──
if [ "$SKIP_BACKEND" = false ]; then
    step "Starting Flask backend..."
    cd "$BACKEND_DIR"

    # Create/activate venv if needed
    VENV_DIR="$BACKEND_DIR/.venv"
    if [ ! -d "$VENV_DIR" ]; then
        echo -e "  ${GRAY}Creating Python virtual environment...${NC}"
        $PYTHON_CMD -m venv .venv
    fi

    # Determine activation path
    if [ -f "$VENV_DIR/bin/activate" ]; then
        source "$VENV_DIR/bin/activate"
    elif [ -f "$VENV_DIR/Scripts/activate" ]; then
        # Git Bash on Windows
        source "$VENV_DIR/Scripts/activate"
    fi

    # Install dependencies
    echo -e "  ${GRAY}Installing Python dependencies...${NC}"
    pip install -r requirements.txt --quiet 2>/dev/null

    # Start Flask in background
    export FLASK_ENV=development
    export FLASK_DEBUG=1
    python wsgi.py &
    FLASK_PID=$!
    PIDS+=($FLASK_PID)

    ok "Flask API starting on http://localhost:5000 (PID: $FLASK_PID)"

    # Give Flask a moment to start
    sleep 3
fi

# ── 3. React Frontend ──
if [ "$SKIP_FRONTEND" = false ]; then
    step "Starting React frontend..."
    cd "$FRONTEND_DIR"

    # Install npm dependencies if node_modules missing
    if [ ! -d "node_modules" ]; then
        echo -e "  ${GRAY}Installing npm dependencies...${NC}"
        npm install --silent 2>/dev/null
    fi

    if [ "$BUILD_FRONTEND" = true ]; then
        step "Building frontend for production..."
        npm run build
        ok "Production build complete in dist/"
    else
        # Start Vite dev server in background
        npm run dev &
        VITE_PID=$!
        PIDS+=($VITE_PID)

        ok "Vite dev server starting on http://localhost:3000 (PID: $VITE_PID)"
        sleep 3
    fi
fi

# ── Summary ──
echo -e "\n${GREEN}╔══════════════════════════════════════════╗${NC}"
echo -e "${GREEN}║   All services started!                  ║${NC}"
echo -e "${GREEN}╠══════════════════════════════════════════╣${NC}"
if [ "$SKIP_DOCKER" = false ]; then
    echo -e "${GREEN}║   MySQL:    localhost:3306               ║${NC}"
fi
if [ "$SKIP_BACKEND" = false ]; then
    echo -e "${GREEN}║   API:      http://localhost:5000        ║${NC}"
fi
if [ "$SKIP_FRONTEND" = false ] && [ "$BUILD_FRONTEND" = false ]; then
    echo -e "${GREEN}║   Web App:  http://localhost:3000        ║${NC}"
fi
echo -e "${GREEN}╠══════════════════════════════════════════╣${NC}"
echo -e "${GREEN}║   Default login: admin / admin123        ║${NC}"
echo -e "${GREEN}║   Press Ctrl+C to stop all services      ║${NC}"
echo -e "${GREEN}╚══════════════════════════════════════════╝${NC}"

# ── Wait for background processes ──
echo -e "\n${GRAY}── Waiting for services (Ctrl+C to stop) ──${NC}\n"
wait
