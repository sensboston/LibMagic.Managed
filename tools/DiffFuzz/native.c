#include <magic.h>
#include <locale.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
static void hex(const char *s){ if(!s) s="(null)"; for(;*s;++s) printf("%02x",(unsigned char)*s); }
int main(int c, char **v){
  setlocale(LC_ALL,"C"); tzset();
  magic_t d=magic_open(MAGIC_NONE), m=magic_open(MAGIC_MIME_TYPE);
  if(magic_load(d,v[1])||magic_load(m,v[1])) { fprintf(stderr,"load\n"); return 1; }
  FILE *l=fopen(v[2],"r"); char line[4096];
  while(fgets(line,sizeof line,l)){ line[strcspn(line,"\n")]=0;
    FILE *f=fopen(line,"rb"); fseek(f,0,SEEK_END); long n=ftell(f); fseek(f,0,SEEK_SET);
    unsigned char *b=malloc(n?n:1); fread(b,1,n,f); fclose(f);
    hex(magic_buffer(d,b,n)); putchar('\t'); hex(magic_buffer(m,b,n)); putchar('\n'); fflush(stdout); free(b); }
  return 0; }
