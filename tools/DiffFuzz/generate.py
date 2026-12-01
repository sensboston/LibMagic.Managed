import os, random, sys, struct
seeds_dirs, out, n, seed = sys.argv[1].split(':'), sys.argv[2], int(sys.argv[3]), int(sys.argv[4])
seeds=[]
for d in seeds_dirs:
    for r,_,fs in os.walk(d):
        for f in fs:
            p=os.path.join(r,f)
            if not f.endswith('.result') and 0<os.path.getsize(p)<2_000_000: seeds.append(p)
seeds.sort(); rnd=random.Random(seed); os.makedirs(out, exist_ok=True)
with open(out+'.list','w') as L:
    for i in range(n):
        b=bytearray(open(rnd.choice(seeds),'rb').read()); k=rnd.randrange(5)
        if k==0: b=b[:rnd.randrange(len(b)+1)]
        elif k==1:
            for _ in range(rnd.randrange(1,16)): j=rnd.randrange(len(b)); b[j]^=1<<rnd.randrange(8)
        elif k==2:
            for _ in range(rnd.randrange(1,8)): b[rnd.randrange(len(b))]=rnd.choice([0,255,127,128,10])
        elif k==3:
            if len(b)>8: j=rnd.randrange(len(b)-4); b[j:j+4]=struct.pack('<I',rnd.choice([0x7fffffff,0xffffffff,0x80000000,0x7ffffff0,rnd.getrandbits(32)]))
        else: b=b[:rnd.randrange(1,min(len(b),600)+1)]
        if not b: b=bytearray(b'\0')
        p=f'{out}/{i:06d}.bin'; open(p,'wb').write(b); L.write(p+'\n')
print(len(seeds),'seeds')
