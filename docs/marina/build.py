import json, os
D = os.path.dirname(os.path.abspath(__file__))
t=open(os.path.join(D,'Marina.tpl.html'),encoding='utf-8').read()
ag=open(os.path.join(D,'..','prototipo','Agenda.dc.html'),encoding='utf-8').read()
i=ag.index('      appts: ['); j=ag.index('\n      ]\n    };',i)
seed=ag[i+len('      appts: '):j]+'\n      ]'
js=lambda f: json.dumps(json.load(open(f,encoding='utf-8')),ensure_ascii=False,separators=(',',':')).replace('<','\\u003c')
motor=open(os.path.join(D,'motor.js'),encoding='utf-8').read().replace("if (typeof module !== 'undefined') module.exports = MarinaMotor;\n",'')
out=t.replace('__MOTOR__',motor).replace('__MODELOS__',js(os.path.join(D,'modelos.json'))).replace('__FRASES__',js(os.path.join(D,'frases.json'))).replace('__CONCL__',js(os.path.join(D,'conclusoes.json'))).replace('__SEED__',seed)
open(os.path.join(D,'Marina.dc.html'),'w',encoding='utf-8').write(out)
