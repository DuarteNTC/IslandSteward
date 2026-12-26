"""Writes the chosen icon (number 4) as pages to photograph: export_icon.py <size>"""
import sys
from icons3 import svg3
n=int(sys.argv[1])
open("export.html","w",encoding="utf-8").write(f"<body style='margin:0;background:transparent'><div style='width:{n}px;height:{n}px;border-radius:{n*.2}px;overflow:hidden'>{svg3(3,n)}</div>")
