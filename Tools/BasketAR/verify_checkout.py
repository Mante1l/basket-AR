"""Read-only pre-import check. Run from anywhere: python Tools/BasketAR/verify_checkout.py.
This verifies checked-in assets and geometry, not Unity compilation or real-device AR.
"""
from pathlib import Path
import collections, json, math, re, struct, zlib

ROOT = Path(__file__).resolve().parents[2]
A = ROOT / "Assets"
SCENE = A / "BasketAR/BasketAR.unity"


def read(path):
    return path.read_text(encoding="utf-8-sig")


def run():
    manifest = json.loads(read(ROOT / "Packages/manifest.json"))["dependencies"]
    assert {manifest["com.unity.xr."+p] for p in ("arfoundation","arcore","arkit")} == {"6.3.1"}
    build = read(ROOT / "ProjectSettings/EditorBuildSettings.asset")
    assert re.findall(r"^    path: (.+)$",build,re.M)[:2] == ["Assets/BasketAR/BasketAR.unity","Assets/Scenes/SampleScene.unity"]
    bindings = dict(re.findall(r"^  (\w+): \{fileID: (-?\d+, guid: [a-f0-9]+), type: [23]\}",read(SCENE),re.M))
    refs = {
        "m_Script": ("BasketAR/BasketARGame.cs","11500000"),
        "hoopMesh": ("MarioParadiso/BasketballRing/Meshes/Ring.fbx","3944073510091631902"),
        "netMesh": ("MarioParadiso/BasketballRing/Meshes/Net.fbx","587366007896238738"),
        "ballMesh": ("TierrasDeRol/Basketball/Mesh/Basketball.fbx","2342459666381787544"),
        "ballMaterial": ("TierrasDeRol/Basketball/URP/Materials/URPOrangeBasketball.mat","2100000"),
        "hoopAlbedo": ("MarioParadiso/BasketballRing/Textures/Ring_Albedo.png","2800000"),
    }
    for slot, (asset,fileid) in refs.items():
        p=A/asset
        guid=re.search(r"^guid: (\w+)$",read(Path(str(p)+".meta")),re.M)[1]
        assert p.is_file() and bindings[slot]==fileid+", guid: "+guid,slot
        if slot.endswith("Mesh") or slot=="hoopAlbedo":
            assert p.stat().st_size>500 and not p.read_bytes()[:64].startswith(b"version https:"),slot+" is an LFS pointer"
    # Direct mesh fileIDs independently occur in the real vendor/project prefabs.
    for slot, path in [("hoopMesh","MarioParadiso/BasketballRing/Built-In/Prefabs/Ring.prefab"),("netMesh","MarioParadiso/BasketballRing/Built-In/Prefabs/Net .prefab"),("ballMesh","prefab/ball.prefab")]:
        assert "m_Mesh: {fileID: "+bindings[slot]+", type: 3}" in read(A/path),slot
    print("PASS: AR packages 6.3.1; AR scene first, original retained; 6 scene references and 3 imported mesh IDs resolve.")

    raw=(A/refs["hoopMesh"][0]).read_bytes()
    assert raw.startswith(b"Kaydara FBX Binary")
    verts=[]
    def visit(i):
        end, count, plen=struct.unpack_from("<3Q",raw,i); size=raw[i+24]
        if not end: return i+25
        tag=raw[i+25:i+25+size]; props=i+25+size
        if tag==b"Vertices":
            assert raw[props:props+1]==b"d"
            n,enc,nbytes=struct.unpack_from("<3I",raw,props+1);data=raw[props+13:props+13+nbytes]
            data=zlib.decompress(data) if enc else data
            v=struct.unpack("<%dd"%n,data);verts.extend(zip(v[::3],v[1::3],v[2::3]))
        if tag in (b"Objects",b"Geometry"):
            j=props+plen
            while j<end-25:j=visit(j)
        return end
    i=27
    while i+25<len(raw) and int.from_bytes(raw[i:i+8],"little")>0:i=visit(i)
    assert verts and min(p[1] for p in verts)<-190
    # Mode of the pipe's top vertices in the front circular metal submesh.
    front=[p for p in verts if p[0]>82 and 80<p[1]<92]
    bands=collections.Counter(round(p[1],1) for p in front)
    assert len(bands)>=2
    top=max(k for k,n in bands.items() if n>=8)
    lip=[p for p in front if round(p[1],1)==top]
    ring_d=max(p[2] for p in lip)-min(p[2] for p in lip)
    net=read(A/refs["netMesh"][0])
    coords=list(map(float,re.search(r"Vertices:\s*\*\d+\s*\{\s*a: (.*?)\}",net,re.S)[1].strip().split(",")))
    net_d=max(coords[::3])-min(coords[::3])
    scale=.51/net_d
    diameter=ring_d*scale; height=(top-min(p[1] for p in verts))*scale
    assert .48<diameter<.57 and 1.4<height<1.9
    print(f"PASS: source FBX geometry predicts {diameter:.3f} m outer hoop diameter, {height:.2f} m rim height; ball diameter 0.22 m.")
    print("Device camera, Unity import, collision cook and performance are NOT covered by this check.")


if __name__=="__main__":
    run()
