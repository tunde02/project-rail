def varint(b,i):
    r=0;s=0
    while True:
        x=b[i];i+=1;r|=(x&0x7f)<<s;s+=7
        if x<0x80:return r,i
def parse(b,depth=0,maxd=6):
    out=[];i=0
    try:
        while i<len(b):
            k,i=varint(b,i);f=k>>3;t=k&7
            if f==0:return None
            if t==0:v,i=varint(b,i);out.append((f,v))
            elif t==1:out.append((f,int.from_bytes(b[i:i+8],'little')));i+=8
            elif t==5:out.append((f,int.from_bytes(b[i:i+4],'little')));i+=4
            elif t==2:
                l,i=varint(b,i);sub=b[i:i+l];i+=l
                if i>len(b):return None
                p=parse(sub,depth+1) if depth<maxd and l>0 else None
                if p is not None and p: out.append((f,p))
                else:
                    try: out.append((f,sub.decode('utf-8')[:80]))
                    except: out.append((f,('bytes',l)))
            else:return None
    except Exception: return None
    return out
