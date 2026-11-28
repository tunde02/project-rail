import sqlite3,sys,os,glob,shutil,json,datetime
sys.path.insert(0,os.path.dirname(__file__))
from pb import parse
S=os.path.dirname(__file__)
def g(lst,f):
    if not isinstance(lst,list):return None
    for k,v in lst:
        if k==f:return v
def ts(meta):
    t=g(meta,1); return g(t,1) if t else None
out=[]
for base in [os.path.expanduser('~/.gemini/antigravity/conversations'),os.path.expanduser('~/.gemini/antigravity-cli/conversations')]:
    for f in glob.glob(base+'/*.db'):
        cid=os.path.basename(f)[:-3]
        os.makedirs(os.path.join(S,'agy','copy'),exist_ok=True)
        tgt=os.path.join(S,'agy','copy',cid+'.db')
        for ext in ['','-wal','-shm']:
            if os.path.exists(f+ext): shutil.copy(f+ext,tgt+ext)
            elif os.path.exists(tgt+ext): os.remove(tgt+ext)
        try:
            c=sqlite3.connect(tgt)
            rows=c.execute("select idx,step_type,metadata,step_payload from steps order by idx").fetchall()
        except Exception as e:
            print('skip',cid,e);continue
        blob=b''.join((p or b'') for _,_,_,p in rows)
        is_rail=blob.count(b'project-rail')
        root=None;prompts=[];gens=[]
        for idx,t,m,p in rows:
            mm=parse(m) or []
            r=g(mm,20)
            if r and g(r,4): root=g(r,4)
            if t==14:
                pp=parse(p) or [];u=g(pp,19);txt=g(u,2) if isinstance(u,list) else None
                prompts.append((ts(mm),txt if isinstance(txt,str) else '?'))
            elif t==15:
                u=g(mm,9)
                if isinstance(u,list):
                    gens.append(dict(rid=g(u,11),ts=ts(mm),inp=g(u,2) or 0,cr=g(u,5) or 0,out=g(u,3) or 0,model=g(u,1)))
        out.append(dict(cid=cid,base=base,root=root,rail=is_rail,prompts=prompts,gens=gens))
        c.close()
json.dump(out,open(os.path.join(S,'agy_convs.json'),'w',encoding='utf-8'),ensure_ascii=False)
for o in sorted(out,key=lambda o:(o['gens'][0]['ts'] if o['gens'] else 0)):
    t0=o['gens'][0]['ts'] if o['gens'] else None
    d=datetime.datetime.fromtimestamp(t0,datetime.timezone.utc).strftime('%m-%d %H:%M') if t0 else '-'
    tot=sum(x['inp']+x['cr']+x['out'] for x in o['gens'])
    print(d,o['cid'][:8],'root=',(o['root'] or '')[:8],'rail',o['rail'],'prompts',len(o['prompts']),'gens',len(o['gens']),f'{tot/1e6:.2f}M',repr((o['prompts'][0][1] if o['prompts'] else '')[:50]))
