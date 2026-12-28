using LamMotCham.Domain;
using LamMotCham.Infrastructure.Windows;

int passed=0;
void Assert(bool condition,string name){if(!condition)throw new Exception("FAILED: "+name);passed++;Console.WriteLine("PASS: "+name);}
void Reject(Action run,string name){bool rejected=false;try{run();}catch(ArgumentException){rejected=true;}catch(InvalidOperationException){rejected=true;}Assert(rejected,name);}
long g=PartitionPlanner.GiB;
var disk=new DiskSnapshot(0,3,"unit-test-identity",1024L*1024,500*g,380*g,140*g,true,"OK","FullyDecrypted/Off");
var plan=PartitionPlanner.Create(disk,100);
Assert(plan.NewCBytes==400*g && plan.NewDBytes==100*g,"normal partition math");
Assert(PartitionPlanner.Matches(plan,disk),"unchanged snapshot matches");
Assert(!PartitionPlanner.Matches(plan,disk with {DiskId="another"}),"disk identity changes rejected");
Assert(!PartitionPlanner.Matches(plan,disk with {FreeBytes=101*g}),"free space changes rejected");
Assert(!PartitionPlanner.Matches(plan,disk with {Eligible=false}),"ineligible snapshot rejected");
Reject(()=>PartitionPlanner.Create(disk,0),"zero partition size blocked");
Reject(()=>PartitionPlanner.Create(disk,500),"oversize partition blocked");
Reject(()=>PartitionPlanner.Create(disk with {Eligible=false,Reason="Encrypted"},100),"encrypted disk blocked");
Reject(()=>PartitionPlanner.Create(disk with {OffsetBytes=1},100),"unaligned layout blocked");
Reject(()=>PartitionPlanner.Create(disk with {FreeBytes=20*g},100),"low free space blocked");
Reject(()=>PartitionPlanner.Create(disk with {DiskId=""},100),"unknown disk identity blocked");
Assert(!DiskService.ApplyEnabled,"write operations gated in preview");
Assert(DeviceNameRules.Valid("LAPTOP-001"),"valid device name");
Assert(!DeviceNameRules.Valid("123456"),"digits-only blocked");
Assert(!DeviceNameRules.Valid("name' ; bad"),"special character injection blocked");
Assert(!DeviceNameRules.Valid("16-charactername"),"long device name blocked");
Assert(!DeviceNameRules.Valid("LAPTOP-"),"trailing hyphen blocked");
Assert(WingetInstaller.Catalog.Count==13,"catalog contains 13 packages");
Assert(WingetInstaller.Catalog.Select(p=>p.Id).Distinct().Count()==WingetInstaller.Catalog.Count,"unique package IDs");
Assert(WingetInstaller.Catalog.Where(p=>p.NeedsSeparateConsent).All(p=>!p.DefaultSelected),"optional consent packages deselected");
Assert(DefaultChecklist.Items.Count==22,"22 checklist items");
Assert(DefaultChecklist.Items.Select(i=>i.Id).Distinct().Count()==DefaultChecklist.Items.Count,"check IDs unique");
Assert(WindowsOperations.Catalog.Select(p=>p.Id).Distinct().Count()==WindowsOperations.Catalog.Count,"unique operations");
Console.WriteLine($"All {passed} checks passed. No actual installers, registry writes, disk writes, cleanup or device settings were run.");
