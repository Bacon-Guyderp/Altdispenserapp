"""Read a 3D Scanner App .glb (positions, UVs, triangles and the embedded texture bytes) with numpy only."""
import json, struct, base64, numpy as np
def read_glb(path):
    data=open(path,'rb').read(); off=12; doc=binc=None
    while off<len(data):
        ln,kind=struct.unpack_from('<II',data,off); ch=data[off+8:off+8+ln]
        if kind==0x4E4F534A: doc=json.loads(ch)
        elif kind==0x004E4942: binc=ch
        off+=8+ln
    bufs=[binc if 'uri' not in b else base64.b64decode(b['uri'].split(',',1)[1]) for b in doc['buffers']]
    def acc(i):
        a=doc['accessors'][i]; bv=doc['bufferViews'][a['bufferView']]; src=bufs[bv['buffer']]
        n={'SCALAR':1,'VEC2':2,'VEC3':3}[a['type']]; dt={5126:np.float32,5125:np.uint32,5123:np.uint16}[a['componentType']]
        st=bv.get('byteStride',0); start=bv.get('byteOffset',0)+a.get('byteOffset',0)
        if st and st!=n*np.dtype(dt).itemsize: return np.ndarray((a['count'],n),dt,src,start,(st,np.dtype(dt).itemsize)).copy()
        return np.frombuffer(src,dt,a['count']*n,start).reshape(a['count'],n).copy()
    p=doc['meshes'][0]['primitives'][0]
    P=acc(p['attributes']['POSITION']).astype(np.float64); UV=acc(p['attributes']['TEXCOORD_0']).astype(np.float64); F=acc(p['indices']).reshape(-1,3).astype(np.int64)
    bv=doc['bufferViews'][doc['images'][0]['bufferView']]; img=bufs[bv['buffer']][bv.get('byteOffset',0):bv.get('byteOffset',0)+bv['byteLength']]
    return P,UV,F,img
