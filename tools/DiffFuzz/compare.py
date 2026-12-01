import sys, collections
a=open(sys.argv[1]).read().splitlines(); b=open(sys.argv[2]).read().splitlines(); paths=open(sys.argv[3]).read().splitlines()
assert len(a)==len(b)==len(paths),(len(a),len(b),len(paths))
dd=dm=exc=0; ex=collections.Counter(); samples=[]
h=lambda s: bytes.fromhex(s).decode('latin1') if not s.startswith('EXC') else s
for p,x,y in zip(paths,a,b):
    xd,xm=x.split('\t'); yd,ym=y.split('\t')
    if 'EXC' in y: exc+=1
    if xm!=ym: dm+=1
    if xd!=yd:
        dd+=1; key=h(xd)[:50]; ex[key]+=1
        if len(samples)<25: samples.append((p,h(xd)[:110],h(yd)[:110]))
print(f'files={len(paths)} desc_diff={dd} mime_diff={dm} managed_exc={exc}')
for k,v in ex.most_common(15): print(v, repr(k))
for p,x,y in samples: print(p,'\n  C:',x,'\n  M:',y)
sys.exit(1 if dd or dm or exc else 0)
