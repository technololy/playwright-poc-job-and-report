#!/bin/bash

# Trap Ctrl+C and exit to gracefully shut down the background host
trap 'echo "Shutting down Agent.Host..."; kill $HOST_PID 2>/dev/null; exit' INT TERM EXIT

echo "Starting Agent.Host in the background..."
cd Agent.Host
dotnet run &
HOST_PID=$!
cd ..

echo "Starting Agent.UI.Maui in the foreground..."
cd Agent.UI.Maui
dotnet run --framework net10.0-maccatalyst
