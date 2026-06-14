#!/bin/bash

# Ensure port 5033 is free before starting
lsof -ti:5033 | xargs kill -9 2>/dev/null

# Trap Ctrl+C and exit to gracefully shut down the background host
trap 'echo "Shutting down Agent.Host..."; lsof -ti:5033 | xargs kill -9 2>/dev/null; exit' INT TERM EXIT

echo "Starting Agent.Host in the background..."
cd Agent.Host
dotnet run &
HOST_PID=$!
cd ..

echo "Starting Agent.UI.Maui in the foreground..."
cd Agent.UI.Maui
dotnet run --framework net10.0-maccatalyst

# dotnet run on Mac Catalyst launches the app and exits immediately.
# We must wait for the actual app process to close before the script exits,
# otherwise the EXIT trap fires instantly and kills the Host.

# Give the app a moment to launch
sleep 3

# Wait while the app is running
while pgrep -q -f "Agent.UI.Maui"; do
  sleep 1
done

echo "MAUI App closed."
