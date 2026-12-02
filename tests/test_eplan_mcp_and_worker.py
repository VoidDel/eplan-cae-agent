#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Automated Integration Test Suite for EPLAN Electrical CAE Agent:
  1. Offline IEC 60364 Load Calculator + DRC Fire/Overcurrent Detection + Multi-Brand Catalog
  2. Bidirectional EPLAN <-> Siemens TIA Portal V21.1 AutomationML (.aml) & Spec Roundtrip
  3. Live C# Eplan.Worker.exe (REST + /mcp Streamable HTTP + Eplan.Client CLI + MCP Bridge)
"""

import copy
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MCP_SCRIPT = ROOT / "mcp" / "eplan_mcp_server.py"
WORKER_EXE = ROOT / "src" / "Eplan.Worker" / "bin" / "Release" / "net48" / "Eplan.Worker.exe"
EXAMPLE_GEN = ROOT / "examples" / "gen_pressfit_electrical.py"
EXAMPLE_SPEC_PATH = ROOT / "examples" / "pressfit_electrical_spec.json"


def test_offline_mcp_and_aml_roundtrip(tmp_dir: Path) -> None:
    print("[Test 1/3] Testing Python Stdio MCP (IEC 60364 Load Calc, Overcurrent DRC & TIA V21.1 AML Roundtrip)...")
    subprocess.run([sys.executable, str(EXAMPLE_GEN)], check=True)
    spec = json.loads(EXAMPLE_SPEC_PATH.read_text(encoding="utf-8"))

    # Create an intentionally hazardous spec (32A breaker on 0.75 mm² wire!) to verify DRC_WIRE01 catches it
    bad_spec = copy.deepcopy(spec)
    bad_spec["powerCircuits"][0]["breakerAmpsOverride"] = 32.0
    bad_spec["powerCircuits"][0]["wireCrossSectionMm2Override"] = 0.75

    reqs = [
        {"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-03-26"}},
        {"jsonrpc": "2.0", "id": 2, "method": "tools/list", "params": {}},
        {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "eplan_parts_and_macro_catalog", "arguments": {"query": "SV660N"}}},
        {"jsonrpc": "2.0", "id": 4, "method": "tools/call", "params": {"name": "eplan_calculate_and_validate", "arguments": {"spec": bad_spec}}},
        {"jsonrpc": "2.0", "id": 5, "method": "tools/call", "params": {"name": "eplan_calculate_and_validate", "arguments": {"spec": spec}}},
        {
            "jsonrpc": "2.0",
            "id": 6,
            "method": "tools/call",
            "params": {"name": "eplan_sync_plc_aml", "arguments": {"direction": "eplan_to_tia", "spec": spec, "outputDir": str(tmp_dir / "e2t")}},
        },
    ]

    stdin_bytes = ("\n".join(json.dumps(r, ensure_ascii=False) for r in reqs) + "\n").encode("utf-8")
    proc = subprocess.run([sys.executable, str(MCP_SCRIPT)], input=stdin_bytes, capture_output=True, timeout=30, check=True)
    lines = [json.loads(x) for x in proc.stdout.decode("utf-8").splitlines() if x.strip()]
    assert len(lines) == 6

    # Check catalog hit
    cat = json.loads(lines[2]["result"]["content"][0]["text"])
    assert any("SV660N" in p["modelName"] for p in cat["partsCatalog"])

    # Hazardous 32A on 0.75mm² MUST fail with DRC_WIRE01
    assert lines[3]["result"]["isError"] is True
    bad_rep = json.loads(lines[3]["result"]["content"][0]["text"])
    assert any(i["ruleId"] == "DRC_WIRE01" for i in bad_rep["issues"])

    # Valid spec MUST pass with 0 errors
    assert lines[4]["result"]["isError"] is False
    good_rep = json.loads(lines[4]["result"]["content"][0]["text"])
    assert good_rep["errorCount"] == 0
    assert good_rep["loadSummary"]["recommendedPsu24VAmps"] >= 10.0

    # Verify EPLAN -> TIA V21.1 AML + Spec, then reverse TIA -> EPLAN roundtrip
    e2t = json.loads(lines[5]["result"]["content"][0]["text"])
    aml_file = Path(e2t["amlFilePath"])
    tia_spec_file = Path(e2t["tiaV21SpecFilePath"])
    assert aml_file.exists() and tia_spec_file.exists()

    rev_req = (
        json.dumps(
            {
                "jsonrpc": "2.0",
                "id": 7,
                "method": "tools/call",
                "params": {
                    "name": "eplan_sync_plc_aml",
                    "arguments": {
                        "direction": "tia_to_eplan",
                        "inputFilePath": str(aml_file),
                        "outputDir": str(tmp_dir / "t2e"),
                    },
                },
            }
        )
        + "\n"
    ).encode("utf-8")
    r_proc = subprocess.run([sys.executable, str(MCP_SCRIPT)], input=rev_req, capture_output=True, timeout=20, check=True)
    t2e = json.loads(json.loads(r_proc.stdout.decode("utf-8").strip())["result"]["content"][0]["text"])
    assert t2e["importedStations"] == 1
    assert t2e["autoAssignedTerminalsAndWires"] == 7
    print("  -> Passed!")


def test_worker_and_cli_bridge(tmp_dir: Path) -> None:
    print("[Test 2/3] Testing Eplan.Worker.exe (REST + /mcp Streamable HTTP + Eplan.Client CLI)...")
    port = 15099
    url = f"http://localhost:{port}"
    no_proxy = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    worker = subprocess.Popen(
        [str(WORKER_EXE), "--url", url, "--workdir", str(tmp_dir / "worker_jobs")],
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
    )
    try:
        ready = False
        for _ in range(25):
            try:
                with no_proxy.open(f"{url}/api/health", timeout=2) as resp:
                    h = json.loads(resp.read().decode("utf-8"))
                    if h.get("serviceName") == "Eplan.Worker":
                        ready = True
                        break
            except Exception:
                time.sleep(0.25)
        assert ready, "Eplan.Worker failed to start HTTP listener in time"

        # Test native Streamable HTTP /mcp
        mcp_body = json.dumps(
            {"jsonrpc": "2.0", "id": 11, "method": "tools/call", "params": {"name": "eplan_health_check", "arguments": {}}}
        ).encode("utf-8")
        req = urllib.request.Request(f"{url}/mcp", data=mcp_body, headers={"Content-Type": "application/json"}, method="POST")
        with no_proxy.open(req, timeout=10) as resp:
            out = json.loads(resp.read().decode("utf-8"))
            assert "Eplan.Worker" in out["result"]["content"][0]["text"]

        # Test Eplan.Client CLI build + zip download
        cli_dl = tmp_dir / "cli_out"
        subprocess.run(
            [
                "dotnet",
                "run",
                "--project",
                str(ROOT / "src" / "Eplan.Client" / "Eplan.Client.csproj"),
                "-c",
                "Release",
                "--no-build",
                "--",
                "build",
                "--server",
                url,
                "--spec",
                str(EXAMPLE_SPEC_PATH),
                "--output",
                str(cli_dl),
            ],
            check=True,
            timeout=30,
        )
        assert len(list(cli_dl.glob("*.zip"))) == 1
        print("  -> Passed!")

        print("[Test 3/3] Testing Python MCP -> C# Eplan.Worker Live Bridge...")
        env = os.environ.copy()
        env["EPLAN_WORKER_URL"] = url
        b_req = (
            json.dumps(
                {
                    "jsonrpc": "2.0",
                    "id": 22,
                    "method": "tools/call",
                    "params": {
                        "name": "eplan_build_schematic",
                        "arguments": {"specFilePath": str(EXAMPLE_SPEC_PATH), "outputDir": str(tmp_dir / "bridge_out")},
                    },
                }
            )
            + "\n"
        ).encode("utf-8")
        b_proc = subprocess.run([sys.executable, str(MCP_SCRIPT)], input=b_req, capture_output=True, env=env, timeout=30, check=True)
        b_res = json.loads(b_proc.stdout.decode("utf-8").strip())
        assert b_res["result"]["isError"] is False
        b_data = json.loads(b_res["result"]["content"][0]["text"])
        assert Path(b_data["localDownloadedZip"]).exists()
        assert (tmp_dir / "bridge_out" / "eplan_scripts" / "AutoBuild_ServoPressFit_Cell_EPLAN.cs").exists()
        assert (tmp_dir / "bridge_out" / "manufacturing" / "BOM_PartsList.csv").exists()
        print("  -> Passed!")
    finally:
        worker.terminate()
        try:
            worker.wait(timeout=5)
        except Exception:
            worker.kill()


if __name__ == "__main__":
    tmp = Path(tempfile.mkdtemp(prefix="eplan_cae_test_"))
    try:
        test_offline_mcp_and_aml_roundtrip(tmp)
        test_worker_and_cli_bridge(tmp)
        print("\nALL EPLAN ELECTRICAL CAE AGENT TESTS PASSED SUCCESSFULLY!")
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
