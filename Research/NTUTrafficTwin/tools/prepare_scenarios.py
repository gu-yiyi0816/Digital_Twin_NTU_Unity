"""Rebuild the NTU synthetic research scenarios without changing source project assets.

Requires the bundled SUMO 1.22 tools, no third-party Python packages.
All demand, vehicle parameters and the 25 km/h passenger cap are research assumptions.
"""
from __future__ import annotations
import argparse, collections, hashlib, heapq, json, math, os, random, shutil, struct, sys
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT=Path(__file__).resolve().parents[1]
UNITY=ROOT.parents[1]
SOURCE=UNITY/'Projects'/'MyNTU_Unity_project'/'Assets'/'SUMO'
SEED=20261105

def write_json(path,obj):
    path.write_text(json.dumps(obj,ensure_ascii=False,indent=2),encoding='utf-8')

def hash_file(path):return hashlib.sha256(path.read_bytes()).hexdigest()

def xml_root(name,schema):
    return ET.Element(name,{'xmlns:xsi':'http://www.w3.org/2001/XMLSchema-instance','xsi:noNamespaceSchemaLocation':'http://sumo.dlr.de/xsd/'+schema})

def allows(lane,cls='passenger'):
    if lane.get('allow') is not None:return cls in lane.get('allow').split() or 'all' in lane.get('allow').split()
    return cls not in lane.get('disallow','').split() and 'all' not in lane.get('disallow','').split()

def components(adj):
    visited=set();order=[]
    def visit(v):
        if v in visited:return
        visited.add(v)
        for w in adj[v]:visit(w)
        order.append(v)
    for v in adj:visit(v)
    reverse={v:[] for v in adj}
    for v in adj:
        for w in adj[v]:reverse[w].append(v)
    visited=set();groups=[]
    for v in reversed(order):
        if v in visited:continue
        visited.add(v);stack=[v];group=[]
        while stack:
            q=stack.pop();group.append(q)
            for w in reverse[q]:
                if w not in visited:visited.add(w);stack.append(w)
        groups.append(sorted(group))
    return sorted(groups,key=len,reverse=True)

def shortest(adj,edges,start,end,banned=None):
    queue=[(0,start)];distance={start:0};previous={}
    while queue:
        cost,current=heapq.heappop(queue)
        if cost!=distance.get(current):continue
        if current==end:
            route=[current]
            while current in previous:current=previous[current];route.append(current)
            return list(reversed(route)),cost
        for nxt in adj[current]:
            if nxt==banned:continue
            e=edges[nxt];new=cost+e.getLength()/max(.1,e.getSpeed())
            if new<distance.get(nxt,math.inf):
                distance[nxt]=new;previous[nxt]=current;heapq.heappush(queue,(new,nxt))
    return None,math.inf

def main():
    parser=argparse.ArgumentParser();parser.add_argument('--sumo-home');parser.add_argument('--source',default=str(SOURCE));args=parser.parse_args()
    candidates=[args.sumo_home,os.environ.get('SUMO_HOME'),r'D:\Program Files (x86)\Eclipse\Sumo']
    home=next((Path(p) for p in candidates if p and (Path(p)/'bin'/'sumo.exe').is_file()),None)
    if home is None:raise RuntimeError('SUMO_HOME must identify an installed SUMO containing bin/sumo.exe')
    sys.path.insert(0,str(home/'tools'));import sumolib
    source=Path(args.source);scenarios=ROOT/'scenarios';sources=ROOT/'sources';reports=ROOT/'reports'
    for folder in (scenarios,sources,reports):folder.mkdir(parents=True,exist_ok=True)
    for name in ('NTU_road_step1.net.xml','ntu.rou.xml','NTU_road_fixed.osm'):
        shutil.copy2(source/name,sources/name)
    original=ET.parse(source/'NTU_road_step1.net.xml');netxml=original.getroot()
    normal=[e for e in netxml.findall('edge') if e.get('function')!='internal']
    lane_speeds=collections.Counter(l.get('speed') for e in normal for l in e.findall('lane'))
    modifications=[]
    for edge in netxml.findall('edge'):
        for lane in edge.findall('lane'):
            old=float(lane.get('speed'))
            if allows(lane) and old>6.94:
                lane.set('speed','6.94');modifications.append({'lane':lane.get('id'),'oldSpeed':old,'newSpeed':6.94})
    network_path=scenarios/'ntu_research.net.xml';ET.indent(original,space='    ');original.write(network_path,encoding='utf-8',xml_declaration=True)
    net=sumolib.net.readNet(str(network_path),withPrograms=True)
    all_edges=net.getEdges();edges={e.getID():e for e in all_edges if e.allows('passenger')}
    adjacency={id:sorted(q.getID() for q in e.getAllowedOutgoing('passenger') if q.getID() in edges) for id,e in edges.items()}
    groups=components(adjacency);largest=set(groups[0]);eligible=sorted(id for id in largest if edges[id].getLength()>=35)
    rng=random.Random(SEED);routes={};attempts=0
    while len(routes)<700 and attempts<6000:
        attempts+=1;start,end=rng.sample(eligible,2)
        path,cost=net.getFastestPath(edges[start],edges[end],vClass='passenger',reversalPenalty=30)
        if not path:continue
        # Avoid artificial random-OD trips that immediately reverse the same road.
        if any(a.getFromNode()==b.getToNode() and a.getToNode()==b.getFromNode() for a,b in zip(path,path[1:])):continue
        ids=tuple(e.getID() for e in path);length=sum(e.getLength() for e in path)
        if 400<=length<=3000 and 5<=len(ids)<=45:routes[ids]={'edges':list(ids),'length':round(length,3),'freeFlowTime':round(cost,3)}
    pool=list(routes.values())
    if len(pool)<100:raise RuntimeError('Too few feasible passenger routes for a reproducible experiment')
    usage=collections.Counter(edge for route in pool for edge in route['edges'][1:-1])
    # Pick a commonly traversed link with a route alternative; no fabricated signal is added.
    candidates=[]
    for edge_id,count in usage.most_common(45):
        if edges[edge_id].getLength()<40:continue
        passing=[r for r in pool if edge_id in r['edges'][1:-1]];alternatives=[]
        for route in passing[:40]:
            alt,cost=shortest(adjacency,edges,route['edges'][0],route['edges'][-1],edge_id)
            if alt and cost<route['freeFlowTime']*2.8:
                alternatives.append({'route':route,'alternative':alt,'alternativeCost':round(cost,3)})
        if len(alternatives)>=12:candidates.append((count,len(alternatives),edge_id,alternatives))
    if not candidates:raise RuntimeError('No common edge with sufficient validated bypass routes')
    _,_,event_edge,alternatives=max(candidates,key=lambda q:(q[0]*min(q[1],30),q[1]))
    event_pool=[q['route'] for q in alternatives]
    event={'edgeId':event_edge,'laneIds':[l.getID() for l in edges[event_edge].getLanes() if l.allows('passenger')],
           'begin':150,'end':450,'speed':.8,'restoredSpeed':6.94,'implementation':'SUMO variableSpeedSign in event.add.xml; applies equally to every policy',
           'description':'Synthetic temporary capacity restriction, not a real campus incident',
           'bypassVerifiedRoutes':len(alternatives)}
    add=xml_root('additional','additional_file.xsd');vss=ET.SubElement(add,'variableSpeedSign',{'id':'research_event_bottleneck','lanes':' '.join(event['laneIds'])})
    for t,s in [(0,6.94),(150,.8),(450,6.94)]:ET.SubElement(vss,'step',{'time':str(t),'speed':str(s)})
    ET.indent(add,space='    ');ET.ElementTree(add).write(scenarios/'event.add.xml',encoding='utf-8',xml_declaration=True)
    catalog=[]
    for index,(name,count) in enumerate([('daily',120),('peak',240),('event',90)]):
        local=random.Random(SEED+index);root=xml_root('routes','routes_file.xsd')
        ET.SubElement(root,'vType',{'id':'research_car','vClass':'passenger','maxSpeed':'6.94','accel':'1.5','decel':'4.5','sigma':'0.35','length':'4.5','minGap':'2.5','tau':'1.0','speedFactor':'1.0','speedDev':'0'})
        for i in range(count):
            route=local.choice(event_pool if name=='event' and local.random()<.55 else pool)
            depart=i*600/count
            vehicle=ET.SubElement(root,'vehicle',{'id':name+'_'+str(i).zfill(4),'type':'research_car','depart':f'{depart:.3f}','departLane':'best','departSpeed':'0'})
            ET.SubElement(vehicle,'route',{'edges':' '.join(route['edges'])})
        ET.indent(root,space='    ');ET.ElementTree(root).write(scenarios/(name+'.rou.xml'),encoding='utf-8',xml_declaration=True)
        cfg=xml_root('configuration','sumoConfiguration.xsd');inp=ET.SubElement(cfg,'input')
        ET.SubElement(inp,'net-file',{'value':'ntu_research.net.xml'});ET.SubElement(inp,'route-files',{'value':name+'.rou.xml'})
        if name=='event':ET.SubElement(inp,'additional-files',{'value':'event.add.xml'})
        time=ET.SubElement(cfg,'time')
        for key,value in [('begin','0'),('end','1800'),('step-length','1')]:ET.SubElement(time,key,{'value':value})
        processing=ET.SubElement(cfg,'processing');ET.SubElement(processing,'time-to-teleport',{'value':'-1'})
        random_settings=ET.SubElement(cfg,'random_number');ET.SubElement(random_settings,'seed',{'value':str(SEED)})
        report=ET.SubElement(cfg,'report');ET.SubElement(report,'no-step-log',{'value':'true'});ET.SubElement(report,'duration-log.statistics',{'value':'true'})
        ET.indent(cfg,space='    ');ET.ElementTree(cfg).write(scenarios/(name+'.sumocfg'),encoding='utf-8',xml_declaration=True)
        catalog.append({'id':name,'name':{'daily':'低流量合成日常','peak':'高流量合成需求','event':'共同瓶颈绕行实验'}[name],
          'config':'scenarios/'+name+'.sumocfg','network':'scenarios/ntu_research.net.xml','routes':'scenarios/'+name+'.rou.xml',
          'seed':SEED,'stepLength':1,'begin':0,'end':1800,'demandEnd':600,'vehicles':count,'vType':'research_car','vClass':'passenger',
          'demandSource':'fixed-seed synthetic OD within the largest permitted passenger strongly connected component; no immediate road reversals',
          'selectionNote':'Daily/peak volume supports a stable class demonstration. Event is a smaller, spatially concentrated stress case; absolute totals must not be compared across scenarios as policy effects.',
          'event':event if name=='event' else None,'policies':['baseline','travel_time_reroute']})
    source_location=netxml.find('location').attrib
    bounds=[float(x) for x in source_location['convBoundary'].split(',')]
    roads=[]
    for e in sorted(all_edges,key=lambda e:e.getID()):
        roads.append({'id':e.getID(),'shape':[{'x':round(x,3),'y':round(y,3)} for x,y in e.getShape()],
          'speed':e.getSpeed(),'length':e.getLength(),'passengerAllowed':e.allows('passenger'),'type':e.getType(),
          'laneCount':len(e.getLanes()),'inDemandComponent':e.getID() in largest})
    tls=[]
    for logic in netxml.findall('tlLogic'):
        id=logic.get('id');links=[]
        for c in netxml.findall('connection'):
            if c.get('tl')==id:links.append({'from':c.get('from'),'to':c.get('to'),'index':int(c.get('linkIndex'))})
        tls.append({'id':id,'type':logic.get('type'),'phases':[dict(p.attrib) for p in logic.findall('phase')],'links':links,
          'status':'automatically guessed in source netconvert; not field-verified'})
    network={'schemaVersion':1,'coordinateSystem':'SUMO local XY, metres in UTM zone 51N; not Unity world coordinates',
      'xmin':bounds[0],'ymin':bounds[1],'xmax':bounds[2],'ymax':bounds[3],
      'netOffset':{'x':float(source_location['netOffset'].split(',')[0]),'y':float(source_location['netOffset'].split(',')[1])},
      'convBoundary':source_location['convBoundary'],'origBoundary':source_location['origBoundary'],'projection':source_location['projParameter'],
      'boundary':[{'x':bounds[0],'y':bounds[1]},{'x':bounds[2],'y':bounds[1]},{'x':bounds[2],'y':bounds[3]},{'x':bounds[0],'y':bounds[3]}],
      'boundaryLabel':'network extent only; not a verified campus property boundary','boundaryIsCampus':False,
      'roads':roads,'trafficLights':tls,'event':event,'sourceNetworkSha256':hash_file(source/'NTU_road_step1.net.xml'),
      'speedAssumption':'Passenger-capable lanes capped at 6.94 m/s (25 km/h) for this model only; not observed legal limits.',
      'coverageNote':'Recovered campus-range network. Completeness of roads outside campus has not been established.'}
    write_json(ROOT/'network.json',network)
    write_json(ROOT/'scenario_catalog.json',{'schemaVersion':1,'seed':SEED,'scenarios':catalog,'defaultScenario':'daily',
        'coordinateSystem':network['coordinateSystem'],'limitations':[network['speedAssumption'],network['coverageNote'],
        'Demand and vehicle parameters are synthetic. Results are model outputs, not live measurements.',
        'Original lane permissions and connections are preserved. Routes use only the 300-edge main passenger component.',
        'Automatic teleports are disabled; unfinished and not-yet-departed demand must be reported, not silently dropped.']})
    route_issues=[];source_routes=ET.parse(source/'ntu.rou.xml').getroot().findall('vehicle')
    for v in source_routes:
        ids=v.find('route').get('edges').split()
        for a in ids:
            if a not in edges:route_issues.append({'vehicle':v.get('id'),'edge':a,'issue':'not passenger-permitted'})
        for a,b in zip(ids,ids[1:]):
            if a in adjacency and b not in adjacency[a]:route_issues.append({'vehicle':v.get('id'),'connection':[a,b],'issue':'not passenger-connected'})
    osm=ET.parse(source/'NTU_road_fixed.osm').getroot()
    audit={'source':str(source),'sourceHashes':{p.name:hash_file(p) for p in sources.iterdir() if p.is_file()},
      'osmGenerator':osm.get('generator'),'osmUpload':osm.get('upload'),'osmWays':len(osm.findall('way')),
      'sourceProvenanceNote':'The OSM-shaped file was exported by ogr2osm from local GIS data; it is not established as a direct OpenStreetMap extract.',
      'ordinaryEdges':len(normal),'ordinaryLanes':sum(len(e.findall('lane')) for e in normal),'sourceLaneSpeedsMps':dict(lane_speeds),
      'ordinaryEdgeTypes':dict(collections.Counter(e.get('type') for e in normal)),
      'passengerAllowedEdges':len(edges),'passengerSccSizes':[len(g) for g in groups],'excludedSmallComponents':groups[1:],
      'automaticTlsCount':len(tls),'sourceRouteVehicles':len(source_routes),'sourceRoutePermissionOrConnectivityIssues':route_issues,
      'modifiedLaneCount':len(modifications),'modifications':modifications,'routePoolSize':len(pool),'event':event,
      'eventBypassExamples':[{'original':a['route']['edges'],'alternative':a['alternative'],'alternativeCost':a['alternativeCost']} for a in alternatives[:5]],
      'otherAssets':{'Carla_SUMO':'README describes working SUMO/CARLA bridge; NTU network hash matches this project; has AOI SHP, UTM road SHP, XODR and CityEngine project.',
       'Carla_SUMO-master':'Older upstream bridge README and generic code, not an improved NTU network.',
       'NT_CE':'Top-level data/map directories found, no better traffic scenario identified during focused inspection.',
       'ntu_typ_xml':'Contains generic 100 km/h highway defaults, but the actual imported source network has 50 km/h on all ordinary lanes.'},
      'networkBoundary':source_location,'sources':['https://sumo.dlr.de/docs/Simulation/Routing.html','https://sumo.dlr.de/docs/Tools/Trip.html','https://sumo.dlr.de/docs/Simulation/Traffic_Lights.html']}
    aoi=Path(r'F:\Project\Carla_SUMO\simulations\NTU\NTU_AOI.shp')
    if aoi.is_file():
        raw=aoi.read_bytes();audit['foundAOI']={'file':str(aoi),'shapeType':struct.unpack_from('<i',raw,32)[0],
          'sourceCoordinateSystem':'WGS84 geographic per .prj','boundsLonLat':list(struct.unpack_from('<4d',raw,36)),
          'status':'user GIS AOI; not independently verified as a campus boundary; not used as a clipping mask'}
    write_json(reports/'network-audit.json',audit)
    print(json.dumps({'routes':len(pool),'componentSizes':[len(g) for g in groups],'eventEdge':event_edge,'bypassRoutes':len(alternatives),'scenarioConfigs':[s['config'] for s in catalog]},ensure_ascii=False))

if __name__=='__main__':main()
