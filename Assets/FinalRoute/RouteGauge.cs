namespace EllenQA.Final
{
using UnityEngine;

// The final 12 values of the observation packet. Track the first Zone 3 gap
// without moving the player, loading a checkpoint or changing the deadline.
internal sealed class RouteGauge {
    public const int Extra=12;
    bool landed,firstTry;
    int near,departures,jumps,falls,stable,lastTick=-1;
    bool armed,flying,crossing,above=true;
    float groundX;
    // Sample once per physics tick. A return via the lower floor or a teleport cannot land a jump.
    public void Observe(int tick,Vector2 pos,bool controlled,bool grounded,int stage) {
        if(lastTick==tick)return;
        lastTick=tick;
        float x=pos.x,y=pos.y;
        if(!controlled || y<12.55f){
            if(above && !landed && y<12.55f && x>58 && x<65)falls++;
            above=armed=flying=crossing=false;stable=0;
            return;
        }
        if(stage<4 || landed)return;
        if(x<=66.7f && x>=63f && y>=13f)near=1;
        if(grounded && x>=63.5f && x<=71 && Mathf.Abs(y-13.75f)<.45f){
            groundX=x;armed=above=true;flying=crossing=false;stable=0;
        }
        if(armed && !grounded && y>14.02f && groundX>=63f){
            armed=false;flying=true;jumps++;
        }
        if(!crossing && (armed || flying) && x<63.5f && x>61f){
            crossing=true;departures++;
        }
        if(stage==5 && crossing && flying && grounded && x<=60.5f && x>=53 && Mathf.Abs(y-13.75f)<.45f){
            if(++stable>=2){landed=true;firstTry=falls==0;}
        } else stable=0;
    }
    public void Write(float[] a,int deadline,Vector2 pos,int stage,int point){
        int i=a.Length-Extra;
        a[i++]=0;a[i++]=near;a[i++]=departures;a[i++]=jumps;a[i++]=falls;
        a[i++]=landed?1:0;a[i++]=firstTry?1:0;a[i++]=deadline;
        if(stage>=16)return;
        var b=Boundaries.checks[stage][point];
        a[i++]=b.x-pos.x;a[i++]=b.y-pos.y;a[i++]=b.z;a[i]=b.w;
    }
}
}
