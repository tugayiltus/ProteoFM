#!/usr/bin/env bash
# Gives the space that Docker no longer uses back to the Mac. Colima does this only once a week, and until then the
# file of its disk keeps growing with every build. Only empty blocks go: no image, volume or container is touched.
set -euo pipefail

# Where Colima mounts the disk that holds the data of Docker.
DOCKER_DISK=/mnt/lima-colima

if ! command -v colima > /dev/null || ! colima status > /dev/null 2>&1; then
  echo "Colima does not run here. There is nothing to give back."
  exit 0
fi
colima ssh -- sudo fstrim --verbose "$DOCKER_DISK"
