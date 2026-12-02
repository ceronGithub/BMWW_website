#!/usr/bin/env bash
# Patakbuhin sa loob ng clone ng BMWW_website, branch slider_lapping
set -e
git checkout slider_lapping
git pull
git apply --index fix-dashboard-paths.patch
git commit -m "fix: move Dashboard files out of repo root; restore TDK-TPC MainWindow.xaml.cs"
git push
