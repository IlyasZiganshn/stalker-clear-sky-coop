import os
import shutil
import socket
import tempfile
import time

import pytest
import win32api
import win32con
import win32gui
from pywinauto import Application


REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
LAUNCHER_EXE = os.path.join(REPO_ROOT, "ClearSkyCoopLauncher.exe")
CONFIG_PATH = os.path.join(REPO_ROOT, "launcher_config.ini")
CRASH_LOG_PATH = os.path.join(REPO_ROOT, "launcher_crash.log")


def find_by_name(win, target_name, control_type=None, timeout=6.0):
    deadline = time.time() + timeout
    while time.time() < deadline:
        for desc in win.descendants():
            try:
                props = desc.element_info
                if props.name == target_name or props.automation_id == target_name:
                    if control_type is None or props.control_type == control_type:
                        return desc
            except Exception:
                continue
        time.sleep(0.15)
    sample = []
    for desc in win.descendants():
        try:
            props = desc.element_info
            sample.append(f"{props.control_type}:{props.name!r}/{props.automation_id!r}")
        except Exception:
            pass
    raise AssertionError(
        f"Could not find UIA descendant name={target_name!r}, type={control_type!r}. Visible: {sample[:30]}"
    )


def wm_click(ctrl):
    try:
        ctrl.invoke()
        return
    except Exception:
        pass
    hwnd = ctrl.handle
    win32api.PostMessage(hwnd, win32con.WM_LBUTTONDOWN, win32con.MK_LBUTTON, 0x00050005)
    win32api.PostMessage(hwnd, win32con.WM_LBUTTONUP, 0, 0x00050005)


def set_text_value(ctrl, value):
    ctrl.iface_value.SetValue(value)


@pytest.fixture
def clean_launcher_session():
    had_config = os.path.exists(CONFIG_PATH)
    backup_path = None
    if had_config:
        fd, backup_path = tempfile.mkstemp(prefix="csc_cfg_bak_", suffix=".ini")
        os.close(fd)
        shutil.copy2(CONFIG_PATH, backup_path)

    if os.path.exists(CRASH_LOG_PATH):
        os.remove(CRASH_LOG_PATH)

    app = Application(backend="uia").start(LAUNCHER_EXE)
    try:
        win = app.window(title="S.T.A.L.K.E.R. Clear Sky - Tactical PDA Co-op")
        win.wait("visible", timeout=12)
        yield app, win
    finally:
        try:
            if app.is_process_running():
                app.kill()
        except Exception:
            pass
        if backup_path and os.path.exists(backup_path):
            shutil.copy2(backup_path, CONFIG_PATH)
            os.remove(backup_path)
        elif not had_config and os.path.exists(CONFIG_PATH):
            os.remove(CONFIG_PATH)


def test_launcher_full_uia_flow(clean_launcher_session):
    app, win = clean_launcher_session

    # 1. Verify Maximize/Restore cycle without hardware mouse warping
    max_btn = find_by_name(win, "Maximize", control_type="Button")
    wm_click(max_btn)
    time.sleep(0.25)
    assert win.rectangle().width() >= 980

    wm_click(find_by_name(win, "Maximize", control_type="Button"))
    time.sleep(0.25)

    # 2. Edit Player Callsign and trigger Lobby Scan
    callsign = find_by_name(win, "PlayerCallsign", control_type="Edit")
    set_text_value(callsign, "E2E_Stalker")
    assert callsign.get_value() == "E2E_Stalker"

    wm_click(find_by_name(win, "ScanLobby", control_type="Button"))
    time.sleep(0.25)

    # 3. Navigate across all 4 pages via UIA button Invoke
    wm_click(find_by_name(win, "NavHost", control_type="Button"))
    find_by_name(win, "HostServerName", control_type="Edit")

    host_name = find_by_name(win, "HostCallsign", control_type="Edit")
    set_text_value(host_name, "E2E_Host")

    broadcast_toggle = find_by_name(win, "HostBroadcastToggle")
    wm_click(broadcast_toggle)
    time.sleep(0.1)
    wm_click(broadcast_toggle)

    wm_click(find_by_name(win, "NavSettings", control_type="Button"))
    game_path_edit = find_by_name(win, "GamePathInput", control_type="Edit")
    assert game_path_edit.get_value() is not None
    find_by_name(win, "DeployModFiles", control_type="Button")

    wm_click(find_by_name(win, "NavDiag", control_type="Button"))
    find_by_name(win, "GenerateDiagZip", control_type="Button")
    telemetry_ctrl = find_by_name(win, "DiagTelemetryText")
    telemetry_text = win32gui.GetWindowText(telemetry_ctrl.handle)
    assert "NETWORK UPLINK" in telemetry_text
    assert "CO-OP RUNTIME" in telemetry_text

    # Minimal UI contract: session creator on JOIN and one join lamp.
    wm_click(find_by_name(win, "NavLobby", control_type="Button"))
    find_by_name(win, "JoinLamp")
    join_button = find_by_name(win, "JoinSelected", control_type="Button")
    assert win32gui.GetWindowText(join_button.handle) == "Join game"

    for _ in range(5):
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as beacon:
            beacon.sendto(
                b"CS_COOP_BEACON_V1|QA session|QA_Host|27016|marsh|1|4",
                ("127.0.0.1", 27015),
            )
        time.sleep(0.4)
        wm_click(find_by_name(win, "ScanLobby", control_type="Button"))
        time.sleep(0.4)
    server_list = find_by_name(win, "ServerList")
    assert server_list.item_count() >= 1
    item = server_list.children()[1]
    item.click_input()
    time.sleep(0.25)
    assert "Join QA_Host" in win32gui.GetWindowText(join_button.handle)
    assert "QA_Host" in win32gui.GetWindowText(find_by_name(win, "JoinLamp").handle)

    wm_click(find_by_name(win, "NavLobby", control_type="Button"))
    direct_host = find_by_name(win, "DirectHostInput", control_type="Edit")
    set_text_value(direct_host, "192.168.1.50")
    find_by_name(win, "DirectConnect", control_type="Button")

    # 4. Graceful close via TitleBar Close button
    wm_click(find_by_name(win, "Close", control_type="Button"))
    deadline = time.time() + 6.0
    while time.time() < deadline and app.is_process_running():
        time.sleep(0.1)

    assert not app.is_process_running(), "Launcher did not exit cleanly on Close click"
    assert not os.path.exists(CRASH_LOG_PATH), "Unexpected launcher_crash.log created"

    # 5. Confirm config persisted cleanly before fixture cleanup
    assert os.path.exists(CONFIG_PATH)
    with open(CONFIG_PATH, "r", encoding="utf-8") as f:
        cfg = f.read()
    assert "PlayerName=E2E_Stalker" in cfg
    assert "HostPlayerName=E2E_Host" in cfg
    assert "DirectIp=192.168.1.50" in cfg
