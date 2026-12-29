# A estrela do Zelo: gás turbulento na superfície e um arco de plasma que segue as linhas de um campo magnético.
# Precisa de numpy e Pillow.
#   python estrela.py arco PASTA      calcula os fios do arco       (uns 20 s)
#   python estrela.py gas PASTA       calcula a superfície          (uns 30 s; pode rodar junto com o arco)
#   python estrela.py imagens PASTA   monta marca-*.png e icone-*.png a partir dos dois
import sys, os
import numpy as np
from PIL import Image
MODO, PASTA = sys.argv[1], sys.argv[2]
N, ESC, CX, CY = 1400, .70, -.085, .095              # lado, raio e centro da estrela na imagem
FOCO = np.array([.70, .68, .13]); FOCO /= np.linalg.norm(FOCO)   # de onde sai o arco
TOM = {'gelo': ([.96, .86, .74], [1., .985, .95]), 'ambar': ([1., .36, .06], [1., .80, .48]), 'rubro': ([1., .13, .09], [1., .55, .46])}
unit = lambda v: v/np.linalg.norm(v, axis=-1, keepdims=True)

def desfoca(a, s, volta=False):
    p = 0 if volta else int(3*s)+1; b = a if volta else np.pad(a, p, 'edge'); f = np.fft.rfftn(b)
    for i, m in enumerate(b.shape):
        w = np.fft.rfftfreq(m) if i == b.ndim-1 else np.fft.fftfreq(m); f = f*np.exp(-2*(np.pi*s*w)**2).reshape([-1 if j == i else 1 for j in range(b.ndim)])
    b = np.fft.irfftn(f, s=b.shape, axes=tuple(range(b.ndim))); return b if volta else np.maximum(b[p:-p, p:-p], 0)

# ---------- arco ----------
def cargas(ab, an=.10, q=6., prof=.84):
    u = unit(np.cross([0, 0, 1.], FOCO)); t = np.cos(an)*u+np.sin(an)*np.cross(FOCO, u); return [(unit(FOCO+s*ab*t)*prof, s*q) for s in (1, -1)]
def campo(P, C):
    B = 0
    for s, q in C: d = P-s; B = B+q*d/((d**2).sum(-1, keepdims=True)**1.5+1e-6)
    return B
def rumo(P, C, ds): return unit(campo(P+unit(campo(P, C))*ds*.5, C))
def arco(C, n, total, fios, hmin, hmax, abre, grosso, ds, seed):
    r = np.random.default_rng(seed); S = unit(C[0][0]); F = unit(S+r.normal(size=(fios*5, 3))*abre); P = F*1.002; alto = np.zeros(len(P)); fim = np.zeros(len(P), bool); comp = np.zeros(len(P))
    for _ in range(170):   # só entram os fios que voltam para a superfície
        P = np.where(fim[:, None], P, P+rumo(P, C, .024)*.024); R = np.linalg.norm(P, axis=1); alto = np.maximum(alto, R-1); comp += ~fim*.024; fim |= R < 1
    bom = np.where(fim & (alto > hmin) & (alto < hmax))[0][:fios]; g = r.integers(0, len(bom), total); b = np.exp(r.normal(0, .95, len(bom)))[g]; fase = r.random(len(bom))[g]*6.28
    P = unit(F[bom][g]+r.normal(size=(total, 3))*grosso)*1.002; vivo = np.ones(total, bool); img = np.zeros(n*n)
    for _ in range(int(comp[bom].max()/ds)+4):
        u = np.where(vivo)[0]
        if len(u) < 40: break
        B = rumo(P[u], C, ds); Q = P[u]+B*(ds*r.random(len(u)))[:, None]; P[u] += B*ds; vivo[u[np.linalg.norm(P[u], axis=1) < 1]] = False
        h = np.linalg.norm(Q, axis=1)-1; I = b[u]*(.45+.55*np.exp(-h/.16))*(.75+.25*np.sin(h*14+fase[u]))*((h > 0) & ((Q[:, 2] > 0) | (np.hypot(Q[:, 0], Q[:, 1]) > 1)))
        X = ((Q[:, 0]*ESC+CX)+1)*n/2; Y = ((-Q[:, 1]*ESC+CY)+1)*n/2; x0 = np.floor(X).astype(int); y0 = np.floor(Y).astype(int); fx = X-x0; fy = Y-y0
        for dx, dy, p in ((0, 0, (1-fx)*(1-fy)), (1, 0, fx*(1-fy)), (0, 1, (1-fx)*fy), (1, 1, fx*fy)):
            a = x0+dx; o = y0+dy; ok = (a >= 0) & (a < n) & (o >= 0) & (o < n); img += np.bincount(o[ok]*n+a[ok], (I*p)[ok], n*n)
    return img.reshape(n, n)*n/900*(22000/total)*(ds/.011)

# ---------- superfície ----------
def gas(n):
    T = np.random.default_rng(5).normal(size=(96,)*3).astype(np.float32); T = desfoca(T, 1., True); T /= T.std(); t = T.ravel(); m = 96
    def am(P, k, o=0):
        L = [(P[..., i]*k+17*i+31.7*o) % m for i in range(3)]; I = [np.floor(l).astype(np.int32) for l in L]; F = [(l-i).astype(np.float32) for l, i in zip(L, I)]; I = [i % m for i in I]; J = [(i+1) % m for i in I]; s = 0
        for a in (0, 1):
            for b in (0, 1):
                for c in (0, 1): s = s+t[((J[0] if a else I[0])*m+(J[1] if b else I[1]))*m+(J[2] if c else I[2])]*(F[0] if a else 1-F[0])*(F[1] if b else 1-F[1])*(F[2] if c else 1-F[2])
        return s
    def gira(P, k, o): e = .35/k; E = np.eye(3); return np.cross(P, np.stack([am(P+e*E[i], k, o)-am(P-e*E[i], k, o) for i in range(3)], -1))
    nuvem = lambda P, k, v, o: sum(am(P, k*2.03**i, o+i)*.62**i for i in range(v)); rede = lambda P, k, o: 1-2*np.abs(np.tanh(.9*am(P, k, o)))
    X, Y = grade(n); d = np.hypot(X, Y) < 1; P = np.stack([X[d], Y[d], np.sqrt(1-X[d]**2-Y[d]**2)], -1); W = P.copy()
    for k, a in ((5, .030), (11, .012), (24, .005)): W = W+a*gira(unit(W), k, k)
    Q = W.copy(); g = 0
    for _ in range(7): Q = Q+.0045*gira(unit(Q), 13, 3); g = g+am(Q, 58, 2)+.7*am(Q, 120, 4)
    a = .60*g/7**.75+.34*nuvem(W, 8, 3, 9); b = .55*rede(W, 17, 1)+.42*rede(W, 37, 3)+.34*nuvem(W, 5, 2, 19)+.16*nuvem(W, 85, 2, 23); x = a/a.std()+b/.6; return ((x-x.mean())/x.std()).astype(np.float32)
def grade(n): y, x = np.mgrid[0:n, 0:n]; return ((x+.5)/n*2-1-CX)/ESC, -((y+.5)/n*2-1-CY)/ESC

# ---------- luz e cor: devolve cor pré-multiplicada e transparência ----------
def revela(A, tx, tom='gelo', corpo=2.1, arco=1., ctr=.56):
    n = A.shape[0]; X, Y = grade(n); R = np.hypot(X, Y); d = R < 1; mu = np.sqrt(1-R[d]**2); p = X[d]*FOCO[0]+Y[d]*FOCO[1]+mu*FOCO[2]; ang = np.arccos(np.clip(p, -1, 1))
    L = np.zeros((n, n)); L[d] = corpo*(.035+.50*np.clip(.5+.5*p, 0, 1)**2.6+1.25*np.exp(-(ang/.55)**2))*(.16+.70*mu**.5+.9*(1-mu)**5)*np.exp(ctr*tx-ctr**2/2)
    y, x = np.mgrid[0:n, 0:n]/n; lado = np.clip(.5+.5*((x-.46)-(y-.55))*1.82, 0, 1); q = np.maximum(R-1, 0)
    L += arco*.029*A**.86+np.where(d, 0, np.exp(-q/.05)*.075+np.exp(-q/.17)*.022)*corpo*(.25+1.5*lado**2); gl = .15*desfoca(L, .004*n)+.12*desfoca(L, .014*n)+.075*desfoca(L, .04*n)
    return cor(L, gl, np.clip((1-R)*ESC*n/2+.5, 0, 1), tom)
def cor(L, gl, cheio, tom):
    n = L.shape[0]; t, q = [np.array(c) for c in TOM[tom]]; w = np.clip(L/1.7, 0, 1)[..., None]**.8; y, x = (np.mgrid[0:n, 0:n]+.5)/n*2-1; e = np.clip((1-np.hypot(x, y))/.14, 0, 1); e = (e*e*(3-2*e))[..., None]
    c = (1-np.exp(-1.15*np.clip((L[..., None]*(t*(1-w)+q*w)+gl[..., None]*t)*e, 0, None)**1.18))**(1/2.2); return c, np.maximum(c.max(-1), cheio)[..., None]
def reduz(a, n): return np.stack([np.asarray(Image.fromarray(a[..., i].astype(np.float32)).resize((n, n), Image.LANCZOS)) for i in range(a.shape[-1])], -1).clip(0, 1)

# ---------- tamanhos mínimos: a mesma ideia com menos traço. Luz lisa e um arco só, afinado nas pontas e separado do corpo ----------
def simples(px, raio, vao, grosso, k=16):
    n = px*k; m = .5*(vao+grosso)*raio*.707; cx, cy = -m, m; y, x = (np.mgrid[0:n, 0:n]+.5)/n*2-1; X = (x-cx)/raio; Y = -(y-cy)/raio; R = np.hypot(X, Y); borda = lambda v: np.clip(v*raio*n/2+.5, 0, 1); d = borda(1-R)
    p = (X+Y)*.7071; b = (Y-X)*.7071; mu = np.sqrt(np.clip(1-R**2, 0, 1)); L = d*(.07+1.75*np.clip(.5+.5*(p*.9+.3*mu), 0, 1)**2.6)
    circ = lambda topo, r: r-np.hypot(p-(topo-r), b); fora, dentro = circ(1+vao+grosso, 1.02), circ(1+vao, 1.0); t = borda(fora)*(1-borda(dentro))*borda(R-1-vao*.55)
    return cor(np.maximum(L, t*2.2), .10*desfoca(L, .02*n)+.10*desfoca(L+t, .06*n), np.maximum(d, t), 'gelo')

def telha(c, a, raio=.225):
    n = c.shape[0]; y, x = (np.mgrid[0:n, 0:n]+.5)/n*2-1; L = .965; r = raio*2; q = np.hypot(np.clip(abs(x)-(L-r), 0, None), np.clip(abs(y)-(L-r), 0, None))-r+np.minimum(np.maximum(abs(x), abs(y))-(L-r), 0)
    m = np.clip(-q*n/2+.5, 0, 1)[..., None]; t = ((y+1)/2)[..., None]; base = .062*(1-t)+.030*t; fio = np.clip(1-abs(q+1.6/n)*n/2.6, 0, 1)[..., None]*(.26*(1-t)**1.5+.05); return (c+(base+fio)*(1-a))*m, m
def salva(nome, c, a): Image.fromarray((np.concatenate([np.where(a > 1e-4, c/np.maximum(a, 1e-4), 0), a], -1).clip(0, 1)*255+.5).astype('uint8')).save(os.path.join(PASTA, nome+'.png'), optimize=True)

if MODO == 'arco':
    C = cargas(.34); np.save(f'{PASTA}/arco.npy', np.maximum(arco(C, N, 36000, 300, .16, .62, .125, .0020, .0065, 2)+.5*arco(C, N, 9000, 150, .03, .16, .05, .0018, .008, 9), 0))
if MODO == 'gas': np.save(f'{PASTA}/gas.npy', gas(N))
if MODO == 'imagens':
    A, tx = np.load(f'{PASTA}/arco.npy'), np.load(f'{PASTA}/gas.npy')
    for t, k in (('gelo', {}), ('ambar', dict(corpo=1.75, ctr=.50, arco=.9)), ('rubro', dict(corpo=1.15, ctr=.75, arco=.67))):
        c, a = revela(A, tx, t, **k); salva('marca-'+t, reduz(c, 1000), reduz(a, 1000))
    for n, k in ((256, dict(corpo=2.4, arco=1.2)), (128, dict(corpo=2.8, arco=1.6, ctr=.48)), (64, dict(corpo=3.2, arco=1.5, ctr=.42))): c, a = revela(A, tx, **k); salva(f'icone-{n}', *telha(reduz(c, n), reduz(a, n)))
    c, a = simples(136, .62, .21, .22, 6); salva('marca-pequeno', reduz(c, 136), reduz(a, 136))
    for n, r, v, g in ((48, .61, .155, .17), (40, .61, .16, .185), (32, .60, .17, .20), (24, .59, .19, .23), (20, .58, .22, .26), (16, .56, .25, .30)): c, a = simples(n, r, v, g); salva(f'icone-{n}', *telha(reduz(c, n), reduz(a, n)))
