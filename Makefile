# Runs the tray app. Quit it from its tray icon.
.PHONY: run
run:
	dotnet run -c Release --project src/Cluenaut.Tray
