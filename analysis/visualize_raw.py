#!/usr/bin/env python3
"""
3D visualizer for RawDataLogger frames CSV.

Usage:
    python visualize_raw.py                          # file picker opens
    python visualize_raw.py path/to/frames.csv
    python visualize_raw.py path/to/frames.csv --trial 3 --task PlaceObjectTask

Controls:
    Slider  – scrub through frames
    Play    – animate at ~30 Hz
    Mouse   – rotate / zoom the 3D view
"""

import argparse
import sys
import tkinter as tk
from tkinter import filedialog
import numpy as np
import pandas as pd
import matplotlib.pyplot as plt
import matplotlib.animation as animation
from mpl_toolkits.mplot3d.art3d import Poly3DCollection
from matplotlib.widgets import Slider, Button

RAY_LENGTH  = 1.5   # metres to extend rays for display
CUBE_SIZE   = 0.50  # ForceTarget cube size (metres) — uniform 0.5×0.5×0.5 m
DARK_BG     = "#1a1a2e"
PLAY_FPS    = 30

# Axis limits — all in Unity world coordinates (X=right, Y=up, Z=forward)
LIM_UNITY_X = (-5.0,  5.0)   # right/left:  PlaceObject ±2.5m, CatchObject ±4m
LIM_UNITY_Y = (0,  3.0)   # up/down:     below table → above HoldPosition zone
LIM_UNITY_Z = (-2.0,  5.0)   # forward:     around task Z≈1.5


# ── data ─────────────────────────────────────────────────────────────────────

def load(path, trial=None, task=None):
    df = pd.read_csv(path, sep=";", dtype=str)
    num = [c for c in df.columns if c not in ("participant_id", "task", "interaction_mode")]
    df[num] = df[num].apply(pd.to_numeric, errors="coerce")
    if trial is not None:
        df = df[df["global_trial"] == trial]
    if task is not None:
        df = df[df["task"] == task]
    return df.reset_index(drop=True)


# ── geometry ──────────────────────────────────────────────────────────────────

def cube_faces(cx, cy, cz, size=CUBE_SIZE):
    h = size / 2
    v = np.array([
        [cx-h, cy-h, cz-h], [cx+h, cy-h, cz-h],
        [cx+h, cy+h, cz-h], [cx-h, cy+h, cz-h],
        [cx-h, cy-h, cz+h], [cx+h, cy-h, cz+h],
        [cx+h, cy+h, cz+h], [cx-h, cy+h, cz+h],
    ])
    return [
        [v[0],v[1],v[2],v[3]], [v[4],v[5],v[6],v[7]],
        [v[0],v[1],v[5],v[4]], [v[2],v[3],v[7],v[6]],
        [v[0],v[3],v[7],v[4]], [v[1],v[2],v[6],v[5]],
    ]


# Remap Unity (x,y,z) → plot (x, z, y) so Unity Y (up) becomes the visual vertical axis
def u2p(x, y, z): return x, z, y


def equalize_axes(ax):
    """Expand all three axes to the same range so 1 m looks equal on every axis."""
    lims = np.array([ax.get_xlim3d(), ax.get_ylim3d(), ax.get_zlim3d()])
    centers  = lims.mean(axis=1)
    max_half = (lims[:, 1] - lims[:, 0]).max() / 2
    ax.set_xlim3d(centers[0] - max_half, centers[0] + max_half)
    ax.set_ylim3d(centers[1] - max_half, centers[1] + max_half)
    ax.set_zlim3d(centers[2] - max_half, centers[2] + max_half)
    ax.set_box_aspect([1, 1, 1])


# ── main visualizer ───────────────────────────────────────────────────────────

def build(df):
    fig = plt.figure(figsize=(14, 8), facecolor=DARK_BG)
    ax  = fig.add_subplot(111, projection="3d")
    ax.set_facecolor(DARK_BG)
    ax.set_proj_type("persp", focal_length=0.3)
    for pane in (ax.xaxis.pane, ax.yaxis.pane, ax.zaxis.pane):
        pane.fill = False
        pane.set_edgecolor("#444466")
    for axis in (ax.xaxis, ax.yaxis, ax.zaxis):
        axis.label.set_color("white")
        axis._axinfo["tick"]["color"] = "white"
    ax.tick_params(colors="white")
    ax.set_xlabel("X  (right)")
    ax.set_ylabel("Z  (forward)")
    ax.set_zlabel("Y  (up)")

    title = ax.set_title("", color="white", pad=10)

    # ── ghost trajectories ────────────────────────────────────────────────────
    tgt = df[["target_pos_x", "target_pos_y", "target_pos_z"]].dropna()
    if not tgt.empty:
        px, py, pz = u2p(tgt["target_pos_x"].values,
                         tgt["target_pos_y"].values,
                         tgt["target_pos_z"].values)
        ax.plot(px, py, pz, color="steelblue", alpha=0.18, lw=1, label="Cube path")

    hd = df[["head_pos_x", "head_pos_y", "head_pos_z"]].dropna()
    if not hd.empty:
        px, py, pz = u2p(hd["head_pos_x"].values,
                         hd["head_pos_y"].values,
                         hd["head_pos_z"].values)
        ax.plot(px, py, pz, color="gray", alpha=0.15, lw=1, label="Head path")

    # u2p maps Unity(x,y,z) → plot(x,z,y) so Unity Y (up) becomes the visual vertical axis
    ax.set_xlim(*LIM_UNITY_X)   # plot X = Unity X
    ax.set_ylim(*LIM_UNITY_Z)   # plot Y = Unity Z (depth)
    ax.set_zlim(*LIM_UNITY_Y)   # plot Z = Unity Y (up)
    equalize_axes(ax)           # expand smaller axes so 1 m = same size on all three

    # ── dynamic objects (updated each frame) ──────────────────────────────────
    def line(color, lw=1.5, label=None):
        return ax.plot([], [], [], "-", color=color, lw=lw, label=label)[0]

    def dot(color, ms=7, marker="o", label=None):
        return ax.plot([], [], [], marker, color=color, ms=ms,
                       markeredgewidth=0.5, markeredgecolor="white", label=label)[0]

    hand_left_ray  = line("royalblue",   label="Hand L ray")
    hand_right_ray = line("cornflowerblue", label="Hand R ray")
    eye_ray        = line("cyan",        label="Eye ray")
    head_dot       = dot("white",        ms=6, label="Head")
    hand_left_palm  = dot("royalblue",   ms=6, marker="^", label="Palm L")
    hand_right_palm = dot("cornflowerblue", ms=6, marker="^", label="Palm R")
    hand_dot       = dot("deepskyblue",  ms=7, label="Hand point")
    eye_dot        = dot("cyan",         ms=7, label="Eye point")
    pivot_dot      = dot("gold",         ms=8, label="Pivot")
    steer_dot      = dot("orange",       ms=8, label="Steer")

    cube_art  = [None]

    ax.legend(loc="upper left", fontsize=7, facecolor=DARK_BG,
              labelcolor="white", framealpha=0.6)

    # ── helpers ───────────────────────────────────────────────────────────────

    def set_dot(artist, ux, uy_val, uz_val):
        if pd.notna(ux) and pd.notna(uy_val) and pd.notna(uz_val):
            px, py, pz = u2p(ux, uy_val, uz_val)
            artist.set_data([px], [py])
            artist.set_3d_properties([pz])
        else:
            artist.set_data([], []); artist.set_3d_properties([])

    def set_ray(artist, ox, oy, oz, dx, dy, dz):
        if all(pd.notna(v) for v in (ox, oy, oz, dx, dy, dz)):
            ex, ey, ez = ox + dx*RAY_LENGTH, oy + dy*RAY_LENGTH, oz + dz*RAY_LENGTH
            pox, poy, poz = u2p(ox, oy, oz)
            pex, pey, pez = u2p(ex, ey, ez)
            artist.set_data([pox, pex], [poy, pey])
            artist.set_3d_properties([poz, pez])
        else:
            artist.set_data([], []); artist.set_3d_properties([])

    # ── per-frame update ──────────────────────────────────────────────────────

    def update(i):
        row = df.iloc[int(i)]

        # Cube
        if cube_art[0] is not None:
            cube_art[0].remove(); cube_art[0] = None
        tx, ty, tz = row.get("target_pos_x"), row.get("target_pos_y"), row.get("target_pos_z")
        if all(pd.notna(v) for v in (tx, ty, tz)):
            controlled = row.get("is_controlled", 0) == 1
            color = "#00e676" if controlled else "#ef5350"
            px, py, pz = u2p(tx, ty, tz)
            faces = cube_faces(px, py, pz)
            poly  = Poly3DCollection(faces, alpha=0.65, facecolor=color,
                                     edgecolor="white", linewidth=0.4)
            ax.add_collection3d(poly)
            cube_art[0] = poly

        # Head
        set_dot(head_dot, row.get("head_pos_x"), row.get("head_pos_y"), row.get("head_pos_z"))

        # Rays
        set_ray(hand_left_ray,
                row.get("hand_left_ray_origin_x"), row.get("hand_left_ray_origin_y"), row.get("hand_left_ray_origin_z"),
                row.get("hand_left_ray_dir_x"),    row.get("hand_left_ray_dir_y"),    row.get("hand_left_ray_dir_z"))
        set_ray(hand_right_ray,
                row.get("hand_right_ray_origin_x"), row.get("hand_right_ray_origin_y"), row.get("hand_right_ray_origin_z"),
                row.get("hand_right_ray_dir_x"),    row.get("hand_right_ray_dir_y"),    row.get("hand_right_ray_dir_z"))
        set_ray(eye_ray,
                row.get("eye_ray_origin_x"), row.get("eye_ray_origin_y"), row.get("eye_ray_origin_z"),
                row.get("eye_ray_dir_x"),    row.get("eye_ray_dir_y"),    row.get("eye_ray_dir_z"))

        # Palm positions
        set_dot(hand_left_palm,  row.get("hand_left_palm_x"),  row.get("hand_left_palm_y"),  row.get("hand_left_palm_z"))
        set_dot(hand_right_palm, row.get("hand_right_palm_x"), row.get("hand_right_palm_y"), row.get("hand_right_palm_z"))

        # Points
        set_dot(hand_dot,  row.get("hand_point_x"), row.get("hand_point_y"), row.get("hand_point_z"))
        set_dot(eye_dot,   row.get("eye_point_x"),  row.get("eye_point_y"),  row.get("eye_point_z"))
        set_dot(pivot_dot, row.get("pivot_x"),       row.get("pivot_y"),      row.get("pivot_z"))
        set_dot(steer_dot, row.get("steer_x"),       row.get("steer_y"),      row.get("steer_z"))

        prog  = row.get("activator_progress", 0) or 0
        t_val = row.get("time_s", i)
        task  = row.get("task", "")
        mode  = row.get("interaction_mode", "")
        title.set_text(
            f"t={t_val:.2f}s  |  dwell={prog:.2f}  |  {'⚡ controlled' if controlled else '○'}"
            f"  |  {task}  [{mode}]  frame {int(i)}/{len(df)-1}"
        )
        return []

    # ── slider + play button ──────────────────────────────────────────────────

    plt.subplots_adjust(bottom=0.14)

    ax_sl  = plt.axes([0.12, 0.06, 0.72, 0.025], facecolor="#333355")
    slider = Slider(ax_sl, "Frame", 0, len(df)-1, valinit=0, valstep=1, color="steelblue")
    slider.label.set_color("white"); slider.valtext.set_color("white")

    ax_btn  = plt.axes([0.36, 0.01, 0.12, 0.03])
    btn     = Button(ax_btn, "▶  Play", color="#333355", hovercolor="#555577")
    btn.label.set_color("white")

    # View toggle: 3D perspective ↔ 2D front (looking along Unity Z)
    VIEW_3D   = dict(elev=25,  azim=-60)
    VIEW_FRONT = dict(elev=0,  azim=-90)  # looking along Unity Z → shows X vs Y(up)
    view_state = [False]  # False = 3D, True = front

    ax_view = plt.axes([0.58, 0.01, 0.14, 0.03])
    btn_view = Button(ax_view, "2D  front", color="#333355", hovercolor="#555577")
    btn_view.label.set_color("white")

    def on_view(event):
        view_state[0] = not view_state[0]
        if view_state[0]:
            ax.view_init(**VIEW_FRONT)
            ax.set_ylabel("")          # hide depth axis label in front view
            btn_view.label.set_text("3D  free")
        else:
            ax.view_init(**VIEW_3D)
            ax.set_ylabel("Z  (forward)")
            btn_view.label.set_text("2D  front")
        fig.canvas.draw_idle()
    btn_view.on_clicked(on_view)

    ani_ref   = [None]
    is_playing = [False]

    def on_slider(val):
        update(int(slider.val))
        fig.canvas.draw_idle()
    slider.on_changed(on_slider)

    def on_play(event):
        if is_playing[0]:
            if ani_ref[0]: ani_ref[0].event_source.stop()
            is_playing[0] = False
            btn.label.set_text("▶  Play")
        else:
            is_playing[0] = True
            btn.label.set_text("|| Pause")
            def step(_):
                nxt = int(slider.val) + 1
                if nxt >= len(df): nxt = 0
                slider.set_val(nxt)
            ani_ref[0] = animation.FuncAnimation(
                fig, step, interval=int(1000/PLAY_FPS), blit=False,
                cache_frame_data=False, save_count=len(df))
    btn.on_clicked(on_play)

    update(0)
    plt.show()


# ── entry point ───────────────────────────────────────────────────────────────

def pick_file():
    root = tk.Tk()
    root.withdraw()
    path = filedialog.askopenfilename(
        title="Select frames CSV",
        filetypes=[("CSV files", "*_frames.csv"), ("All CSV", "*.csv")],
    )
    root.destroy()
    return path or None


def main():
    parser = argparse.ArgumentParser(description="3D visualizer for RawDataLogger frames CSV")
    parser.add_argument("csv",  nargs="?",  default=None, help="Path to *_frames.csv (omit to open file picker)")
    parser.add_argument("--trial", "-t", type=int, default=None, help="Filter: global_trial index")
    parser.add_argument("--task",  "-k", type=str, default=None, help="Filter: task name")
    args = parser.parse_args()

    csv_path = args.csv or pick_file()
    if not csv_path:
        print("No file selected.", file=sys.stderr); sys.exit(1)

    df = load(csv_path, trial=args.trial, task=args.task)
    if df.empty:
        print("No data after filtering.", file=sys.stderr); sys.exit(1)

    print(f"Loaded {len(df)} frames")
    print(f"  trials : {sorted(df['global_trial'].dropna().unique().astype(int).tolist())}")
    print(f"  tasks  : {df['task'].unique().tolist()}")
    print(f"  modes  : {df['interaction_mode'].unique().tolist()}")

    build(df)


if __name__ == "__main__":
    main()
