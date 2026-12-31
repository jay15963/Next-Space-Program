#requires -Version 7.0
# Counter logic only. A live trace is still needed to verify Harmony patching.
$ErrorActionPreference='Stop'
$code=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Kin.inc') -Raw
$fields=$code.IndexOf('static PropertyInfo kinPause;', [StringComparison]::Ordinal)
$setup=$code.IndexOf('static void KinSetup(', [StringComparison]::Ordinal)
$begin=$code.IndexOf('static void KinRefresh(', [StringComparison]::Ordinal)
$end=$code.IndexOf('static void KinEnd(', [StringComparison]::Ordinal)
if($fields -lt 0 -or $fields -ge $setup -or $setup -ge $begin -or $begin -ge $end) {
    throw 'Missing probe counters or callbacks'
}
$fixture=@'
using System;
using System.Reflection;
public class KinFixture {
    class Vessel {public bool packed;}
    class Body {
        public bool isKinematic;
        public static implicit operator bool(Body b)=>b!=null;
    }
    class Part {public Body rb,servoRb;public Vessel vessel;}
    static KinFixture live=new KinFixture();
    void Log(string s){throw new Exception(s);}
    //FIELDS
    //CALLBACKS
    static void Feed(Part p,int calls){
        KinRefresh(p);
        for(int i=0;i<calls;i++) KinVelocity(p);
        KinRefreshed(p);
    }
    static void Check(bool x,string s){if(kinFailed||!x)throw new Exception(s);}
    public static string Run(){
        kinRemote=new Vessel{packed=true};
        var p=new Part{vessel=kinRemote};
        Feed(p,1);
        Check(kinCalls==0 && kinResumes==0,"Out of scope");
        kinInside=true;
        Feed(p,1); // missing body
        p.rb=new Body{isKinematic=true};
        Feed(p,0); // protected
        p.servoRb=new Body();
        Feed(p,1); // servo fallback
        p.servoRb=null;
        p.rb.isKinematic=false;
        Feed(p,1); // packed, already dynamic
        kinRemote.packed=false;
        Feed(p,1); // normal flight
        p.rb.isKinematic=true;
        Feed(p,1); // unpacked, still kinematic
        Check(kinCalls==6 && kinResumes==5 && kinPacked==4 && kinMissing==1 &&
            kinServo==1 && kinProtected==1 && kinDynamic==2 && kinDynResumes==2 &&
            kinBad==0 && kinErrors==0,"Wrong part classifications");
        kinRemote.packed=true;
        Feed(p,1);
        Check(kinErrors==1 && kinBad==1,"Unexpected write missed");
        p.rb.isKinematic=false;
        Feed(p,0); Feed(p,2);
        Check(kinDynResumes==kinDynamic && kinErrors==3,"A skipped and a duplicated write cancelled out");
        KinRefresh(p); KinVelocity(new Part()); KinRefreshed(p);
        Check(kinErrors==5 && kinPart==null,"Mismatched Part");
        return "PASS per-part probe counters, scope and anomalies";
    }
}
'@
$fixture=$fixture.Replace('//FIELDS',$code.Substring($fields,$setup-$fields)).Replace('//CALLBACKS',$code.Substring($begin,$end-$begin))
Add-Type -TypeDefinition $fixture -CompilerOptions '/nowarn:0169,0414,0649'
[KinFixture]::Run()
